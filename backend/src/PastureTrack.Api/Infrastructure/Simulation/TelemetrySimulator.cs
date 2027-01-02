using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Telemetry;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Simulation;

/// <summary>What a selected collar is made to do.</summary>
public enum SimulatorScenario
{
    Normal,
    BoundaryBreach,
    LowBattery,
    Offline,
}

public enum ScenarioOutcome
{
    Applied,
    DeviceNotFound,

    /// <summary>A breach needs an animal wearing the collar, with an assigned paddock to leave.</summary>
    NotApplicable,
}

public sealed record ActiveScenario(long DeviceId, SimulatorScenario Scenario, DateTime SetAt);

public sealed record SimulatorState(
    bool Running,
    int IntervalSeconds,
    DateTime? StartedAt,
    DateTime? LastCycleAt,
    bool LastCycleFailed,
    long AcceptedReadings,
    long RefusedReadings,
    IReadOnlyList<ActiveScenario> Scenarios);

/// <summary>
/// Makes the collars report (FR-010). One loop on one instance, stopped until told to start. Cycles,
/// including those a scenario asks for, take turns, so they never overlap. Everything here is in
/// memory: a restart forgets it, and leaves the simulator stopped.
/// </summary>
public sealed partial class TelemetrySimulator : BackgroundService
{
    private const int BatchSize = 250;
    private const double RechargedPercent = 95;

    private sealed record Collar(GeoCoordinate Position, GeoCoordinate Origin, double Heading, double Battery,
        long? WearerId);

    private sealed record Source(long DeviceId, string Identifier, double? Latitude, double? Longitude,
        double? Battery, long? WearerId, double? AnimalLatitude, double? AnimalLongitude,
        IReadOnlyList<GeoCoordinate>? Paddock);

    private readonly IServiceScopeFactory _scopes;
    private readonly TelemetryIngestion _ingestion;
    private readonly TimeProvider _clock;
    private readonly ILogger<TelemetrySimulator> _logger;
    private readonly Random _random;

    // Held while readings are generated and stored. Guards the collars and drained too.
    private readonly SemaphoreSlim _cycle = new(1, 1);
    private readonly Dictionary<long, Collar> _collars = [];

    // Collars a LowBattery scenario has run down, until a recharged reading of theirs is stored.
    private readonly HashSet<long> _drained = [];

    // Guards what follows.
    private readonly Lock _sync = new();
    private readonly Dictionary<long, ActiveScenario> _scenarios = [];
    private CancellationTokenSource _changed = new();
    private bool _running;
    private int _intervalSeconds;
    private readonly bool _autoStart;
    private readonly long _maxStoredReadings;
    private readonly bool _retains;
    private bool _waitingForRoom; // Guarded by _cycle.
    private DateTime? _startedAt;
    private DateTime? _lastCycleAt;
    private bool _lastCycleFailed;
    private long _accepted;
    private long _refused;

    public TelemetrySimulator(
        IServiceScopeFactory scopes,
        TelemetryIngestion ingestion,
        TimeProvider clock,
        IOptions<SimulatorSettings> settings,
        IOptions<TelemetrySettings> telemetry,
        ILogger<TelemetrySimulator> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(telemetry);
        _retains = telemetry.Value.RetentionEnabled;
        _scopes = scopes;
        _ingestion = ingestion;
        _clock = clock;
        _logger = logger;
        _intervalSeconds = settings.Value.IntervalSeconds;
        (_autoStart, _maxStoredReadings) = (settings.Value.AutoStart, settings.Value.MaxStoredReadings);
#pragma warning disable CA5394 // Pretend movement, not security.
        _random = settings.Value.Seed is { } seed ? new Random(seed) : new Random();
#pragma warning restore CA5394
    }

    public SimulatorState State()
    {
        lock (_sync)
        {
            return new SimulatorState(_running, _intervalSeconds, _startedAt, _lastCycleAt, _lastCycleFailed,
                _accepted, _refused, [.. _scenarios.Values.OrderBy(s => s.SetAt).ThenBy(s => s.DeviceId)]);
        }
    }

    /// <summary>
    /// Starts reporting, beginning at once. Starting again never adds a second loop; naming another
    /// interval restarts the timer.
    /// </summary>
    public void Start(int? intervalSeconds = null)
    {
        if (intervalSeconds is < SimulatorSettings.MinIntervalSeconds or > SimulatorSettings.MaxIntervalSeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(intervalSeconds));
        }

        lock (_sync)
        {
            var interval = intervalSeconds ?? _intervalSeconds;
            if (_running && interval == _intervalSeconds)
            {
                return;
            }

            if (!_running)
            {
                (_startedAt, _lastCycleAt, _lastCycleFailed, _accepted, _refused) =
                    (_clock.GetUtcNow().UtcDateTime, null, false, 0, 0);
            }

            (_running, _intervalSeconds) = (true, interval);
            Wake();
        }
    }

    /// <summary>Stops reporting. When this returns, no further reading will be stored.</summary>
    public async Task HaltAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            _running = false;
            _startedAt = null;
            Wake();
        }

        // The cycle in flight, if any, is cancelled or finishing; wait for it to be over.
        await _cycle.WaitAsync(cancellationToken);
        _cycle.Release();
    }

    /// <summary>
    /// Changes what one collar does and, unless that is silence, reports once at once through the same
    /// ingestion as any other reading, whether or not the simulator is running.
    /// </summary>
    public async Task<ScenarioOutcome> SetScenarioAsync(
        string deviceIdentifier, SimulatorScenario scenario, CancellationToken cancellationToken = default)
    {
        await _cycle.WaitAsync(cancellationToken);
        try
        {
            var normalised = BusinessIdentifier.Parse(deviceIdentifier).Normalised;
            long? id;
            await using (var scope = _scopes.CreateAsyncScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<PastureTrackDbContext>();
                id = await context.Devices.Where(d => d.NormalisedIdentifier == normalised)
                    .Select(d => (long?)d.Id)
                    .SingleOrDefaultAsync(cancellationToken);
            }

            if (id is not { } device)
            {
                return ScenarioOutcome.DeviceNotFound;
            }

            if (scenario == SimulatorScenario.BoundaryBreach)
            {
                var (sources, _, _) = await LoadAsync(device, cancellationToken);
                if (sources is not [{ WearerId: not null, Paddock: not null }])
                {
                    return ScenarioOutcome.NotApplicable;
                }
            }

            lock (_sync)
            {
                if (scenario == SimulatorScenario.Normal)
                {
                    _scenarios.Remove(device);
                }
                else
                {
                    _scenarios[device] = new ActiveScenario(device, scenario, _clock.GetUtcNow().UtcDateTime);
                }
            }

            // Remembered apart from the scenario, which another one may replace before Normal.
            if (scenario == SimulatorScenario.LowBattery)
            {
                _drained.Add(device);
            }

            if (scenario != SimulatorScenario.Offline)
            {
                await ReportAsync(device, cancellationToken);
            }

            return ScenarioOutcome.Applied;
        }
        finally
        {
            _cycle.Release();
        }
    }

    public override void Dispose()
    {
        _changed.Dispose();
        _cycle.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_autoStart)
        {
            Start();
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            bool running;
            TimeSpan interval;
            CancellationTokenSource wake;
            lock (_sync)
            {
                (running, interval) = (_running, TimeSpan.FromSeconds(_intervalSeconds));
                wake = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, _changed.Token);
            }

            using (wake)
            {
                try
                {
                    if (!running)
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, wake.Token);
                    }
                    else
                    {
                        using var timer = new PeriodicTimer(interval, _clock);
                        do
                        {
                            await RunCycleAsync(wake.Token);
                        }
                        while (await timer.WaitForNextTickAsync(wake.Token));
                    }
                }
                catch (OperationCanceledException) when (wake.IsCancellationRequested)
                {
                    // Started, stopped, re-timed or shutting down: look again.
                }
            }
        }
    }

    /// <summary>Call while holding <see cref="_sync"/>.</summary>
    private void Wake()
    {
        var previous = _changed;
        _changed = new CancellationTokenSource();
        previous.Cancel();
        previous.Dispose();
    }

    /// <summary>One tick. A failure is logged and the next tick tries again; nothing is resent.</summary>
    private async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        await _cycle.WaitAsync(cancellationToken);
        try
        {
            lock (_sync)
            {
                if (!_running)
                {
                    return;
                }
            }

            if (await IsFullAsync(cancellationToken))
            {
                // Retention makes room again, so the run goes on and this report alone is left out.
                if (_retains)
                {
                    if (!_waitingForRoom)
                    {
                        _waitingForRoom = true;
                        LogWaiting(_logger, _maxStoredReadings);
                    }

                    return;
                }

                lock (_sync)
                {
                    (_running, _startedAt) = (false, null);
                    Wake();
                }

                LogFull(_logger, _maxStoredReadings);
                return;
            }

            _waitingForRoom = false;
            await ReportAsync(null, cancellationToken);
            Finished(failed: false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            CycleFailed(exception);
            Finished(failed: true);
        }
        finally
        {
            _cycle.Release();
        }
    }

    /// <summary>Counts the rows held now: ids only grow, and say nothing once readings are removed.</summary>
    private async Task<bool> IsFullAsync(CancellationToken cancellationToken)
    {
        if (_maxStoredReadings <= 0)
        {
            return false;
        }

        await using var scope = _scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PastureTrackDbContext>();
        return await context.Telemetry.LongCountAsync(cancellationToken) >= _maxStoredReadings;
    }

    private void Finished(bool failed)
    {
        lock (_sync)
        {
            (_lastCycleAt, _lastCycleFailed) = (_clock.GetUtcNow().UtcDateTime, failed);
        }
    }

    /// <summary>Generates and stores a reading for one collar, or for every collar that reports.</summary>
    private async Task ReportAsync(long? only, CancellationToken cancellationToken)
    {
        // The collar may change hands between this and the read below, so each reading says whom
        // its position was made for, and ingestion discards it if that is not who wore it then.
        var at = _clock.GetUtcNow().UtcDateTime;
        var (sources, farm, lowBelow) = await LoadAsync(only, cancellationToken);

        Dictionary<long, ActiveScenario> scenarios;
        lock (_sync)
        {
            scenarios = new(_scenarios);
        }

        var readings = new List<TelemetryReading>(sources.Count);
        var recharging = new Dictionary<string, long>();
        foreach (var source in sources)
        {
            var scenario = scenarios.TryGetValue(source.DeviceId, out var set) ? set.Scenario : SimulatorScenario.Normal;
            if (scenario != SimulatorScenario.Offline && Next(source, scenario, farm, lowBelow) is { } collar)
            {
                if (Recharges(source.DeviceId, scenario))
                {
                    recharging[source.Identifier] = source.DeviceId;
                }

                readings.Add(new TelemetryReading(
                    source.Identifier,
                    Math.Round(collar.Position.Latitude, 6),
                    Math.Round(collar.Position.Longitude, 6),
                    Math.Round(collar.Battery, 1),
                    at)
                {
                    MadeFor = new PositionOwner(source.WearerId),
                });
            }
        }

        foreach (var batch in readings.Chunk(BatchSize))
        {
            var result = await _ingestion.IngestAsync(batch, cancellationToken);
            lock (_sync)
            {
                _accepted += result.Accepted;
                _refused += result.Rejected + result.Conflicts;
            }

            // Only now is the recharge delivered. A failure or cancellation above leaves it owed,
            // as does a batch not stored in full: sending a recharged battery again does no harm.
            if (result.Accepted == batch.Length)
            {
                foreach (var reading in batch)
                {
                    if (recharging.TryGetValue(reading.DeviceIdentifier!, out var device))
                    {
                        _drained.Remove(device);
                    }
                }
            }
        }
    }

    private bool Recharges(long device, SimulatorScenario scenario) =>
        scenario == SimulatorScenario.Normal && _drained.Contains(device);

    /// <summary>
    /// The collars that report: those worn, and those that have reported before. A collar that never
    /// has and is on no animal stays in its box unless a scenario names it.
    /// </summary>
    private async Task<(List<Source> Sources, List<IReadOnlyList<GeoCoordinate>> Farm, int LowBelow)> LoadAsync(
        long? only, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PastureTrackDbContext>();
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);

        // A retired paddock is no longer part of the farm.
        var paddocks = (await context.Paddocks.Where(p => p.RetiredAt == null).OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.BoundaryJson })
                .ToListAsync(cancellationToken))
            .Select(p => (p.Id, Boundary: Paddock.TryReadBoundary(p.BoundaryJson)))
            .Where(p => p.Boundary is not null)
            .ToDictionary(p => p.Id, p => p.Boundary!);
        var lowBelow = await context.Farms.Select(f => (int?)f.LowBatteryPercent)
            .SingleOrDefaultAsync(cancellationToken) ?? Farm.DefaultLowBatteryPercent;

        var devices = only is { } id
            ? context.Devices.Where(d => d.Id == id)
            : context.Devices.Where(d => d.LastReceivedAt != null
                || context.DeviceAssignments.Any(a => a.DeviceId == d.Id && a.EndedAt == null));
        var rows = await (
            from d in devices
            join worn in context.DeviceAssignments.Where(x => x.EndedAt == null) on d.Id equals worn.DeviceId into w
            from worn in w.DefaultIfEmpty()
            join animal in context.Livestock on worn.LivestockId equals animal.Id into animals
            from animal in animals.DefaultIfEmpty()
            join placed in context.PaddockAssignments.Where(x => x.EndedAt == null)
                on animal.Id equals placed.LivestockId into p
            from placed in p.DefaultIfEmpty()
            orderby d.Id
            select new
            {
                d.Id,
                d.DeviceIdentifier,
                d.LastLatitude,
                d.LastLongitude,
                d.LastBatteryPercent,
                WearerId = (long?)animal.Id,
                AnimalLatitude = animal.LastLatitude,
                AnimalLongitude = animal.LastLongitude,
                PaddockId = (long?)placed.PaddockId,
            }).AsNoTracking().ToListAsync(cancellationToken);

        var sources = rows.Select(r => new Source(r.Id, r.DeviceIdentifier, r.LastLatitude, r.LastLongitude,
            r.LastBatteryPercent, r.WearerId, r.AnimalLatitude, r.AnimalLongitude,
            r.PaddockId is { } paddock && paddocks.TryGetValue(paddock, out var boundary) ? boundary : null));
        return ([.. sources], [.. paddocks.Values], lowBelow);
    }

#pragma warning disable CA5394 // Pretend movement, not security.
    /// <summary>Where a collar is now and what its battery reads, or null if it cannot be placed.</summary>
    private Collar? Next(
        Source source, SimulatorScenario scenario, List<IReadOnlyList<GeoCoordinate>> farm, int lowBelow)
    {
        // A collar that has changed hands starts again from its new wearer.
        var collar = _collars.TryGetValue(source.DeviceId, out var held) && held.WearerId == source.WearerId
            ? held
            : Place(source, farm, held?.Battery);
        if (collar is null)
        {
            return null;
        }

        var (position, heading) = (collar.Position, collar.Heading);
        if (scenario == SimulatorScenario.BoundaryBreach && source.Paddock is { } left)
        {
            position = Movement.Contains(left, position)
                ? Movement.Outside(left, _random)
                : Movement.Wander(position, heading, p => !Movement.Contains(left, p), _random).Position;
        }
        else if (source.Paddock is { } home && !Movement.Contains(home, position))
        {
            position = Movement.Towards(position, Movement.Centre(home));
        }
        else
        {
            var origin = collar.Origin;
            (position, heading) = Movement.Wander(position, heading, Allowed, _random);

            bool Allowed(GeoCoordinate p) => source.Paddock is { } paddock
                ? Movement.Contains(paddock, p)
                : farm.Count > 0
                    ? farm.Any(area => Movement.Contains(area, p))
                    : Math.Abs(p.Latitude - origin.Latitude) < 0.005 && Math.Abs(p.Longitude - origin.Longitude) < 0.005;
        }

        // Above whatever counts as low, so that the recharge is one.
        var battery = Recharges(source.DeviceId, scenario)
            ? Math.Max(RechargedPercent, Math.Min(100, lowBelow + 1))
            : collar.Battery;
        if (scenario == SimulatorScenario.LowBattery)
        {
            battery = Math.Min(battery, Math.Max(0, lowBelow - 5));
        }

        var next = collar with
        {
            Position = position,
            Heading = heading,
            Battery = Math.Max(0, battery - (0.005 + (_random.NextDouble() * 0.01))),
        };
        _collars[source.DeviceId] = next;
        return next;
    }

    /// <summary>
    /// A worn collar is where its animal is: at the animal's stored position, or else in its paddock.
    /// The collar's own last position, which may be a previous wearer's, places only an unworn one.
    /// </summary>
    private Collar? Place(Source source, List<IReadOnlyList<GeoCoordinate>> farm, double? battery)
    {
        GeoCoordinate? known = source.WearerId is null
            ? At(source.Latitude, source.Longitude)
            : At(source.AnimalLatitude, source.AnimalLongitude);
        var area = source.Paddock
            ?? (farm.Count > 0 ? farm[(int)((source.WearerId ?? source.DeviceId) % farm.Count)] : null);
        if ((known ?? (area is null ? null : Movement.SomewhereIn(area, _random))) is not { } position)
        {
            return null;
        }

        return new Collar(position, position, _random.NextDouble() * 2 * Math.PI,
            battery ?? source.Battery ?? 100, source.WearerId);

        static GeoCoordinate? At(double? latitude, double? longitude) =>
            latitude is { } north && longitude is { } east ? new GeoCoordinate(north, east) : null;
    }
#pragma warning restore CA5394

    [LoggerMessage(LogLevel.Warning,
        "The simulator stopped: {Limit} readings are stored, its configured limit. Reset the database to go on.")]
    private static partial void LogFull(ILogger logger, long limit);

    [LoggerMessage(LogLevel.Warning,
        "The simulator is waiting: {Limit} readings are stored, its configured limit. It reports again once "
        + "expired readings are removed.")]
    private static partial void LogWaiting(ILogger logger, long limit);

    [LoggerMessage(LogLevel.Error, "A simulator cycle failed. Its readings are not resent.")]
    private partial void CycleFailed(Exception exception);
}
