using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PastureTrack.Api.Features.Assignments;
using PastureTrack.Api.Features.Simulator;
using PastureTrack.Api.Features.Telemetry;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Simulation;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>A clock a test moves, whose timers fire only when the test says so.</summary>
internal sealed class TickingClock(DateTime now) : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];

    public DateTime Now { get; set; } = now;

    /// <summary>Lets a test act at the moment the code under test reads the time.</summary>
    public Action? OnRead { get; set; }

    public override DateTimeOffset GetUtcNow()
    {
        OnRead?.Invoke();
        return new(Now, TimeSpan.Zero);
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state, period);
        lock (_timers)
        {
            _timers.Add(timer);
        }

        return timer;
    }

    /// <summary>The intervals of the timers now running.</summary>
    public TimeSpan[] Periods()
    {
        lock (_timers)
        {
            return [.. _timers.Select(t => t.Period)];
        }
    }

    /// <summary>Moves the clock and fires every timer once.</summary>
    public void Tick(TimeSpan by)
    {
        Now += by;
        FakeTimer[] due;
        lock (_timers)
        {
            due = [.. _timers];
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    private sealed class FakeTimer(TickingClock clock, TimerCallback callback, object? state, TimeSpan period) : ITimer
    {
        public TimeSpan Period { get; private set; } = period;

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Period = period;
            return true;
        }

        public void Dispose()
        {
            lock (clock._timers)
            {
                clock._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>
/// A square paddock with two animals in it. COL-A is worn by the first, COL-B is on no animal and has
/// never reported, and COL-C is worn by the second.
/// </summary>
public abstract class TelemetryFixture : IAsyncLifetime
{
    protected static readonly DateTime Start = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    protected static readonly GeoCoordinate[] Square =
        [new(-37, 145), new(-37, 145.01), new(-37.01, 145.01), new(-37.01, 145)];

    private readonly ApiFactory _factory = new();
    private WebApplicationFactory<Program> _host = null!;

    internal TickingClock Clock { get; } = new(Start);

    internal CapturingLoggerProvider Logs { get; } = new();

    internal HttpClient Client { get; private set; } = null!;

    internal long A { get; private set; }

    internal long B { get; private set; }

    internal long ColA { get; private set; }

    internal long ColB { get; private set; }

    internal long ColC { get; private set; }

    internal WebApplicationFactory<Program> Host => _host;

    internal TelemetryIngestion Ingestion => _host.Services.GetRequiredService<TelemetryIngestion>();

    internal TelemetrySimulator Simulator => _host.Services.GetRequiredService<TelemetrySimulator>();

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Settings a particular set of tests adds.</summary>
    protected virtual void Configure(IWebHostBuilder builder)
    {
    }

    public async ValueTask InitializeAsync()
    {
        _host = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Simulator:Seed", "7");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
            builder.ConfigureLogging(logging => logging.AddProvider(Logs));
            Configure(builder);
        });
        Client = _host.CreateClient();
        await using var context = Context();
        await context.Database.MigrateAsync(Token);
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);

        var a = new Domain.Livestock(farm.Id, "LV-A", LivestockType.Cattle);
        var b = new Domain.Livestock(farm.Id, "LV-B", LivestockType.Sheep);
        Device[] collars = [new(farm.Id, "COL-A"), new(farm.Id, "COL-B"), new(farm.Id, "COL-C")];
        var paddock = new Paddock(farm.Id, "North", Square);
        context.AddRange(a, b, paddock);
        context.AddRange(collars);
        await context.SaveChangesAsync(Token);
        (A, B, ColA, ColB, ColC) = (a.Id, b.Id, collars[0].Id, collars[1].Id, collars[2].Id);

        context.AddRange(
            new PaddockAssignment(paddock.Id, A, Start.AddDays(-7)),
            new PaddockAssignment(paddock.Id, B, Start.AddDays(-7)),
            new DeviceAssignment(ColA, A, Start.AddDays(-1)),
            new DeviceAssignment(ColC, B, Start.AddDays(-1)));
        await context.SaveChangesAsync(Token);
    }

    public ValueTask DisposeAsync()
    {
        _host.Dispose();
        _factory.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    internal PastureTrackDbContext Context()
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(_factory.DatabasePath);
        return new PastureTrackDbContext(options.Options);
    }

    internal static TelemetryReading Reading(
        string device, DateTime at, double latitude = -37.005, double longitude = 145.005, double battery = 60) =>
        new(device, latitude, longitude, battery, at);

    internal Task<IngestionResult> IngestAsync(params TelemetryReading[] readings) =>
        Ingestion.IngestAsync(readings, Token);

    internal async Task<List<Telemetry>> ReadingsAsync()
    {
        await using var context = Context();
        return await context.Telemetry.OrderBy(t => t.RecordedAt).ThenBy(t => t.DeviceId).ToListAsync(Token);
    }

    internal async Task<Domain.Livestock> AnimalAsync(long id)
    {
        await using var context = Context();
        return await context.Livestock.SingleAsync(l => l.Id == id, Token);
    }

    internal async Task<Device> CollarAsync(long id)
    {
        await using var context = Context();
        return await context.Devices.SingleAsync(d => d.Id == id, Token);
    }

    internal async Task<long> RevisionAsync()
    {
        await using var context = Context();
        return (await context.Farms.SingleAsync(Token)).LiveRevision;
    }

    internal async Task EndAssignmentAsync(long collar, DateTime at)
    {
        await using var context = Context();
        (await context.DeviceAssignments.SingleAsync(a => a.DeviceId == collar && a.EndedAt == null, Token)).End(at);
        await context.SaveChangesAsync(Token);
    }

    internal async Task WearAsync(long collar, long animal, DateTime from)
    {
        await using var context = Context();
        context.Add(new DeviceAssignment(collar, animal, from));
        await context.SaveChangesAsync(Token);
    }

    internal async Task SqlAsync(string sql)
    {
        await using var context = Context();
        await context.Database.ExecuteSqlRawAsync(sql, Token);
    }
}

/// <summary>FR-010 ingestion: AC-010.3, AC-010.4 and AC-022.5.</summary>
public sealed class TelemetryIngestionTests : TelemetryFixture
{
    [Fact]
    [Trait("Rule", "BR-007")]
    [Trait("Rule", "BR-012")]
    public async Task AnAcceptedReadingUpdatesTheCollarAndItsWearerAsOneChange()
    {
        var revision = await RevisionAsync();
        var at = Start.AddSeconds(-2);

        var result = await IngestAsync(Reading(" col-a ", at, -37.002, 145.003, 55.5));

        Assert.Equal(new IngestionResult(1, 0, 0, 0), result);
        var stored = Assert.Single(await ReadingsAsync());
        Assert.Equal((ColA, (long?)A, at, Start), (stored.DeviceId, stored.LivestockId, stored.RecordedAt, stored.ReceivedAt));
        var collar = await CollarAsync(ColA);
        Assert.Equal((Start, at, 55.5, 0), (collar.LastReceivedAt, collar.LastRecordedAt, collar.LastBatteryPercent, collar.Version));
        var animal = await AnimalAsync(A);
        Assert.Equal((-37.002, 145.003, false, revision + 1, 0),
            (animal.LastLatitude, animal.LastLongitude, animal.LocationStale, animal.LiveRevision, animal.Version));
        Assert.Equal(revision + 1, await RevisionAsync());
    }

    /// <summary>Worn by A until 12:00, by nothing until 13:00, then by B, all delivered afterwards.</summary>
    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task AC022_5_DelayedReadingsBelongToWhoeverWoreTheCollarWhenTheyWereRecorded()
    {
        await EndAssignmentAsync(ColA, Start);
        await EndAssignmentAsync(ColC, Start);
        await WearAsync(ColA, B, Start.AddHours(1));
        Clock.Now = Start.AddHours(2);
        int[] minutes = [65, -5, 30, 60, 0];

        var result = await IngestAsync(
            [.. minutes.Select(m => Reading("COL-A", Start.AddMinutes(m), -37.005 - (m * 0.00001)))]);

        Assert.Equal(5, result.Accepted);
        Assert.Equal(
            [(-5, (long?)A), (0, null), (30, null), (60, (long?)B), (65, (long?)B)],
            (await ReadingsAsync()).Select(t => ((int)(t.RecordedAt - Start).TotalMinutes, t.LivestockId)));
        // A no longer wears it, so nothing here moves A. B is where the newest reading put it.
        Assert.Null((await AnimalAsync(A)).LastLatitude);
        Assert.Equal(-37.005 - 0.00065, (await AnimalAsync(B)).LastLatitude!.Value, 9);
        Assert.Equal(Start.AddMinutes(65), (await CollarAsync(ColA)).LastRecordedAt);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task AfterAReplacementTheOldCollarNoLongerMovesTheAnimal()
    {
        await IngestAsync(Reading("COL-A", Start.AddMinutes(-2), -37.002));
        var assignment = (await Client.GetFromJsonAsync<Features.Livestock.LivestockDetailResponse>(
            $"/api/v1/livestock/{A}", Token))!.Collar!.AssignmentId;
        var replaced = await Client.PostAsJsonAsync("/api/v1/device-assignments",
            new { livestockId = A, deviceId = ColB, replaceExisting = true, expectedAssignmentId = assignment }, Token);
        Assert.Equal(HttpStatusCode.Created, replaced.StatusCode);
        Clock.Now = Start.AddMinutes(1);

        await IngestAsync(
            Reading("COL-A", Start.AddMinutes(-1), -37.003),
            Reading("COL-A", Start.AddSeconds(30), -37.004));

        Assert.Equal([(long?)A, A, null], (await ReadingsAsync()).Select(t => t.LivestockId));
        var animal = await AnimalAsync(A);
        Assert.Equal((-37.002, true), (animal.LastLatitude, animal.LocationStale));
        Assert.Equal(-37.004, (await CollarAsync(ColA)).LastLatitude);

        await IngestAsync(Reading("COL-B", Start.AddMinutes(1), -37.006));
        animal = await AnimalAsync(A);
        Assert.Equal((-37.006, false), (animal.LastLatitude, animal.LocationStale));
    }

    [Fact]
    [Trait("Rule", "BR-008")]
    public async Task AnOlderReadingIsKeptAsHistoryAndMovesNothingBack()
    {
        await IngestAsync(Reading("COL-A", Start, -37.002, battery: 50));
        Clock.Now = Start.AddMinutes(1);

        await IngestAsync(Reading("COL-A", Start.AddMinutes(-3), -37.008, battery: 90));

        Assert.Equal(2, (await ReadingsAsync()).Count);
        var collar = await CollarAsync(ColA);
        Assert.Equal((-37.002, 50.0, Start.AddMinutes(1)), (collar.LastLatitude, collar.LastBatteryPercent, collar.LastReceivedAt));
        Assert.Equal(-37.002, (await AnimalAsync(A)).LastLatitude);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task ALateUploadThatIsNewerMovesTheMarkerButStaysStale()
    {
        Clock.Now = Start.AddHours(1);

        await IngestAsync(Reading("COL-A", Start, -37.002));

        var animal = await AnimalAsync(A);
        Assert.Equal((-37.002, true), (animal.LastLatitude, animal.LocationStale));
    }

    [Fact]
    [Trait("Rule", "BR-002")]
    public async Task AC010_4_InvalidReadingsAreRefusedAndTheValidOnesInTheBatchStillStored()
    {
        var result = await IngestAsync(
            Reading("COL-A", Start),
            Reading("COL-9", Start),
            Reading("", Start),
            Reading("COL-C", Start, latitude: 91),
            Reading("COL-C", Start.AddSeconds(1), longitude: double.NaN),
            Reading("COL-C", Start.AddSeconds(2), battery: 101),
            Reading("COL-C", DateTime.SpecifyKind(Start, DateTimeKind.Local)),
            Reading("COL-C", Start.AddSeconds(61)),
            Reading("COL-C", Start.AddSeconds(60), -37.007));

        Assert.Equal(new IngestionResult(2, 0, 0, 7), result);
        Assert.Equal([ColA, ColC], (await ReadingsAsync()).Select(t => t.DeviceId));
        await using var context = Context();
        Assert.Equal(3, await context.Devices.CountAsync(Token));
        var warnings = Logs.Entries.Where(e => e.Message.StartsWith("Telemetry rejected", StringComparison.Ordinal)).ToList();
        Assert.Equal(7, warnings.Count);
        Assert.Contains(warnings, w => w.Message.Contains("COL-9", StringComparison.Ordinal)
            && w.Message.Contains("UnknownDevice", StringComparison.Ordinal) && w.Level == LogLevel.Warning);
        Assert.DoesNotContain(warnings, w => w.Message.Contains("145.0", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Rule", "BR-008")]
    public async Task ADuplicateChangesNothingAndIsNotANewReceipt()
    {
        await IngestAsync(Reading("COL-A", Start));
        var revision = await RevisionAsync();
        Clock.Now = Start.AddMinutes(10);

        var result = await IngestAsync(Reading("col-a", Start), Reading("COL-A", Start));

        Assert.Equal(new IngestionResult(0, 2, 0, 0), result);
        Assert.Single(await ReadingsAsync());
        Assert.Equal(Start, (await CollarAsync(ColA)).LastReceivedAt);
        Assert.Equal(revision, await RevisionAsync());
    }

    [Fact]
    public async Task TheFirstOfAConflictingPairWinsWithinABatchAndAgainstWhatIsStored()
    {
        var first = await IngestAsync(
            Reading("COL-A", Start, -37.002), Reading("COL-A", Start, -37.003), Reading("COL-A", Start, -37.002));
        var second = await IngestAsync(Reading("COL-A", Start, battery: 1));

        Assert.Equal((new IngestionResult(1, 1, 1, 0), new IngestionResult(0, 0, 1, 0)), (first, second));
        var stored = Assert.Single(await ReadingsAsync());
        Assert.Equal((-37.002, 60.0), (stored.Latitude, stored.BatteryPercent));
        Assert.Equal(2, Logs.Entries.Count(e => e.Message.StartsWith("Telemetry conflicts", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AnUnwornCollarUpdatesItsHealthAndNoAnimal()
    {
        await IngestAsync(Reading("COL-B", Start, battery: 12));

        Assert.Null(Assert.Single(await ReadingsAsync()).LivestockId);
        Assert.Equal(12, (await CollarAsync(ColB)).LastBatteryPercent);
        Assert.Null((await AnimalAsync(A)).LastLatitude);
        Assert.Null((await AnimalAsync(B)).LastLatitude);
    }

    [Fact]
    public async Task ADelayedReadingDoesNotReturnAnArchivedAnimalToMonitoring()
    {
        await IngestAsync(Reading("COL-A", Start, -37.002));
        var animal = await Client.GetFromJsonAsync<Features.Livestock.LivestockDetailResponse>($"/api/v1/livestock/{A}", Token);
        Clock.Now = Start.AddMinutes(1);
        var archived = await Client.PostAsJsonAsync($"/api/v1/livestock/{A}/archive",
            new { version = animal!.Version, expectedAssignmentId = animal.Collar!.AssignmentId, expectedPaddockId = animal.Paddock!.Id }, Token);
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        var before = await AnimalAsync(A);

        await IngestAsync(Reading("COL-A", Start.AddSeconds(90), -37.009), Reading("COL-A", Start.AddSeconds(-30), -37.008));

        var after = await AnimalAsync(A);
        Assert.Equal((before.LastLatitude, before.LiveRevision, before.ArchivedAt), (after.LastLatitude, after.LiveRevision, after.ArchivedAt));
        Assert.Equal([(long?)A, A, null], (await ReadingsAsync()).Select(t => t.LivestockId));
        var map = await Client.GetFromJsonAsync<Features.Map.MapPositionsResponse>("/api/v1/map/positions", Token);
        Assert.DoesNotContain(map!.Items, i => i.Id == A);
    }

    [Fact]
    public async Task AFailurePartWayLeavesNothingBehind()
    {
        var revision = await RevisionAsync();
        await SqlAsync("CREATE TRIGGER boom BEFORE UPDATE ON Livestock BEGIN SELECT RAISE(ABORT, 'boom'); END");

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => IngestAsync(Reading("COL-A", Start)));

        Assert.Empty(await ReadingsAsync());
        Assert.Null((await CollarAsync(ColA)).LastReceivedAt);
        Assert.Equal(revision, await RevisionAsync());
    }

    [Fact]
    public async Task ABatchIsBounded()
    {
        var tooMany = Enumerable.Range(0, TelemetryIngestion.MaxBatchSize + 1)
            .Select(i => Reading("COL-A", Start.AddSeconds(-i))).ToArray();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => IngestAsync(tooMany));
        Assert.Equal(TelemetryIngestion.MaxBatchSize, (await IngestAsync(tooMany[1..])).Accepted);
    }

    [Fact]
    [Trait("Rule", "BR-001")]
    public async Task IngestionAndLabelEditsDoNotOverwriteEachOther()
    {
        var edits = Task.Run(async () =>
        {
            for (var version = 0; version < 15; version++)
            {
                var response = await Client.PutAsJsonAsync($"/api/v1/devices/{ColA}",
                    new { label = $"label {version}", version }, Token);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }, Token);
        var reports = Task.Run(async () =>
        {
            for (var i = 0; i < 30; i++)
            {
                await IngestAsync(Reading("COL-A", Start.AddSeconds(i - 30), battery: 40 + i));
            }
        }, Token);

        await Task.WhenAll(edits, reports);

        var collar = await CollarAsync(ColA);
        Assert.Equal(("label 14", 15, 69.0), (collar.Label, collar.Version, collar.LastBatteryPercent));
        Assert.Equal(30, (await ReadingsAsync()).Count);
    }

    [Fact]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-004")]
    public async Task ReadingsRacingAssignmentChangesAreAttributedByRecordedTime()
    {
        await EndAssignmentAsync(ColA, Start);
        Clock.Now = Start.AddSeconds(1);
        var changes = Task.Run(async () =>
        {
            for (var i = 0; i < 10; i++)
            {
                var assigned = await Client.PostAsJsonAsync(
                    "/api/v1/device-assignments", new { livestockId = A, deviceId = ColB }, Token);
                var body = await assigned.Content.ReadFromJsonAsync<AssignmentResponse>(Token);
                Clock.Now = Clock.Now.AddSeconds(1);
                await Client.PostAsJsonAsync($"/api/v1/device-assignments/{body!.Id}/end", new { }, Token);
                Clock.Now = Clock.Now.AddSeconds(1);
            }
        }, Token);
        var reports = Task.Run(async () =>
        {
            for (var i = 0; i < 60; i++)
            {
                // Always in the past, so that no later change can apply to it.
                await IngestAsync(Reading("COL-B", Start.AddMilliseconds(i * 10)), Reading("COL-B", Clock.Now.AddSeconds(-1)));
            }
        }, Token);

        await Task.WhenAll(changes, reports);

        await using var context = Context();
        var periods = await context.DeviceAssignments.Where(a => a.DeviceId == ColB).ToListAsync(Token);
        foreach (var reading in await context.Telemetry.ToListAsync(Token))
        {
            Assert.Equal(DeviceAssignment.WearerAt(periods, reading.RecordedAt), reading.LivestockId);
        }
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task APositionMadeForSomeoneElseIsRefusedAndTheRestOfTheBatchIsStored()
    {
        var revision = await RevisionAsync();
        var wrong = Reading("COL-A", Start.AddSeconds(-2)) with { MadeFor = new PositionOwner(B) };

        Assert.Equal(new IngestionResult(0, 0, 0, 1), await IngestAsync(wrong));
        Assert.Equal(revision, await RevisionAsync()); // nothing stored, so nothing changed

        var result = await IngestAsync(
            wrong,
            Reading("COL-A", Start.AddSeconds(-1)) with { MadeFor = new PositionOwner(A) },
            Reading("COL-B", Start) with { MadeFor = new PositionOwner(null) },
            Reading("COL-C", Start));

        Assert.Equal(new IngestionResult(3, 0, 0, 1), result);
        Assert.Equal([(long?)A, null, B], (await ReadingsAsync()).Select(t => t.LivestockId));
        Assert.Contains(Logs.Entries, e => e.Message.Contains("WearerChanged", StringComparison.Ordinal));
    }
}

/// <summary>FR-010 simulator: AC-010.1, AC-010.2 and AC-010.5.</summary>
public sealed class TelemetrySimulatorTests : TelemetryFixture
{
    private async Task<SimulatorResponse> StateAsync() =>
        (await Client.GetFromJsonAsync<SimulatorResponse>("/api/v1/simulator", Token))!;

    private async Task<SimulatorResponse> StartAsync(int? interval = null)
    {
        var response = await Client.PostAsJsonAsync("/api/v1/simulator/start", new { intervalSeconds = interval }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SimulatorResponse>(Token))!;
    }

    private async Task StopAsync() =>
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync("/api/v1/simulator/stop", new { }, Token)).StatusCode);

    private Task<HttpResponseMessage> ScenarioAsync(string device, string scenario) =>
        Client.PostAsJsonAsync("/api/v1/simulator/scenarios", new { deviceIdentifier = device, scenario }, Token);

    /// <summary>Waits for the loop, which runs on another thread.</summary>
    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(10, Token);
        }

        Assert.Fail("The simulator did not get there in time.");
    }

    private Task CyclesAsync(long accepted) =>
        UntilAsync(() => Task.FromResult(Simulator.State().AcceptedReadings >= accepted && Clock.Periods().Length == 1));

    [Fact]
    public async Task ItIsStoppedUntilToldToStart()
    {
        var state = await StateAsync();

        Assert.Equal((false, 30, 5, 600), (state.Running, state.IntervalSeconds, state.MinIntervalSeconds, state.MaxIntervalSeconds));
        Assert.Empty(Clock.Periods());
        Assert.Empty(await ReadingsAsync());
    }

    [Fact]
    public async Task AC010_1_And_2_ReportsEveryWornCollarAtOnceAndThenOnEachTick()
    {
        var started = await StartAsync();
        Assert.Equal((true, Start), (started.Running, started.StartedAt));
        await CyclesAsync(2);

        Assert.Equal([TimeSpan.FromSeconds(30)], Clock.Periods());
        Clock.Tick(TimeSpan.FromSeconds(30));
        await CyclesAsync(4);
        await StopAsync();

        var readings = await ReadingsAsync();
        // COL-B has never reported and is on no animal, so it stays silent.
        Assert.Equal([ColA, ColC, ColA, ColC], readings.Select(t => t.DeviceId));
        Assert.Equal([Start, Start, Start.AddSeconds(30), Start.AddSeconds(30)], readings.Select(t => t.RecordedAt));
        Assert.All(readings, t =>
        {
            Assert.InRange(t.Latitude, -37.01, -37);
            Assert.InRange(t.Longitude, 145, 145.01);
            Assert.InRange(t.BatteryPercent, 99.9, 100);
        });
        Assert.False((await AnimalAsync(A)).LocationStale);
    }

    [Fact]
    public async Task StartingAgainAddsNoSecondLoopAndAnotherIntervalReplacesTheTimer()
    {
        await StartAsync(60);
        await CyclesAsync(2);
        await StartAsync();
        await StartAsync(60);
        Assert.Equal(2, Simulator.State().AcceptedReadings);

        Clock.Now = Start.AddSeconds(1);
        await StartAsync(5);
        await CyclesAsync(4);

        Assert.Equal([TimeSpan.FromSeconds(5)], Clock.Periods());
        Assert.Equal(4, (await ReadingsAsync()).Count);
    }

    [Fact]
    public async Task OnceStoppedNothingMoreIsStored()
    {
        await StartAsync();
        await CyclesAsync(2);

        await StopAsync();
        Clock.Tick(TimeSpan.FromMinutes(5));

        var state = await StateAsync();
        Assert.Equal((false, (DateTime?)null), (state.Running, state.StartedAt));
        Assert.Empty(Clock.Periods());
        Assert.Equal(2, (await ReadingsAsync()).Count);
    }

    [Fact]
    public async Task AFailedCycleIsLoggedAndTheNextOneCarriesOn()
    {
        await SqlAsync("CREATE TRIGGER boom BEFORE INSERT ON Telemetry BEGIN SELECT RAISE(ABORT, 'boom'); END");
        await StartAsync();
        await UntilAsync(() => Task.FromResult(Simulator.State().LastCycleFailed));
        Assert.True(Simulator.State().Running);
        Assert.Contains(Logs.Entries, e => e.Level == LogLevel.Error && e.Message.StartsWith("A simulator cycle failed", StringComparison.Ordinal));

        await SqlAsync("DROP TRIGGER boom");
        Clock.Tick(TimeSpan.FromSeconds(30));
        await CyclesAsync(2);

        Assert.False(Simulator.State().LastCycleFailed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(601)]
    [InlineData(-30)]
    public async Task AnIntervalOutsideTheRangeIsRefused(int interval)
    {
        var response = await Client.PostAsJsonAsync("/api/v1/simulator/start", new { intervalSeconds = interval }, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(Simulator.State().Running);
    }

    [Fact]
    public async Task ALowBatteryReportsAtOnceEvenWhenStoppedAndNormalRestoresIt()
    {
        Assert.Equal(HttpStatusCode.OK, (await ScenarioAsync("col-a", "LowBattery")).StatusCode);

        Assert.InRange((await CollarAsync(ColA)).LastBatteryPercent!.Value, 14.9, 15);
        Assert.False((await StateAsync()).Running);

        Clock.Now = Start.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await ScenarioAsync("COL-A", "Normal")).StatusCode);

        Assert.InRange((await CollarAsync(ColA)).LastBatteryPercent!.Value, 94.9, 95);
        Assert.Empty((await StateAsync()).Scenarios);
        // One episode: raised by the low reading and resolved by the recharged one.
        await using var context = Context();
        var alert = Assert.Single(await context.Alerts.ToListAsync(Token));
        Assert.Equal((AlertType.LowBattery, (long?)ColA), (alert.Type, alert.DeviceId));
        Assert.Equal((Start, Start.AddMinutes(1)), (alert.RaisedAt, alert.ResolvedAt));
    }

    /// <summary>One scenario request a minute after the last, then what the collar last reported.</summary>
    private async Task<double> BatteryAfterAsync(string device, string scenario)
    {
        Clock.Now = Clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await ScenarioAsync(device, scenario)).StatusCode);
        var id = device == "COL-A" ? ColA : ColC;
        return (await CollarAsync(id)).LastBatteryPercent!.Value;
    }

    private static void Low(double battery) => Assert.InRange(battery, 14.9, 15);

    private static void Recharged(double battery) => Assert.InRange(battery, 94.9, 95);

    [Theory]
    [InlineData("LowBattery")]
    [InlineData("LowBattery,BoundaryBreach")]
    [InlineData("LowBattery,Offline")]
    [InlineData("LowBattery,Offline,BoundaryBreach")]
    public async Task NormalRechargesADrainedCollarWhateverCameBetween(string before)
    {
        foreach (var scenario in before.Split(','))
        {
            Low(await BatteryAfterAsync("COL-A", scenario));
        }

        Recharged(await BatteryAfterAsync("COL-A", "Normal"));
        Assert.Empty((await StateAsync()).Scenarios);
    }

    [Fact]
    public async Task RepeatedRequestsDrainAndRechargeOncePerDrain()
    {
        Low(await BatteryAfterAsync("COL-A", "LowBattery"));
        Low(await BatteryAfterAsync("COL-A", "LowBattery"));
        var first = await BatteryAfterAsync("COL-A", "Normal");
        Recharged(first);

        // Nothing left to recover: the battery carries on falling rather than jumping back.
        for (var i = 0; i < 12; i++)
        {
            await BatteryAfterAsync("COL-A", "Normal");
        }

        Assert.True(await BatteryAfterAsync("COL-A", "Normal") < first);

        Low(await BatteryAfterAsync("COL-A", "LowBattery"));
        Recharged(await BatteryAfterAsync("COL-A", "Normal"));
    }

    [Fact]
    public async Task EachCollarRecoversOnItsOwn()
    {
        Low(await BatteryAfterAsync("COL-A", "LowBattery"));
        Low(await BatteryAfterAsync("COL-C", "LowBattery"));
        Low(await BatteryAfterAsync("COL-A", "BoundaryBreach"));

        Recharged(await BatteryAfterAsync("COL-A", "Normal"));

        Low((await CollarAsync(ColC)).LastBatteryPercent!.Value);
        Assert.Equal("COL-C", Assert.Single((await StateAsync()).Scenarios).DeviceIdentifier);
        Recharged(await BatteryAfterAsync("COL-C", "Normal"));
    }

    [Fact]
    public async Task ACollarThatRanLowByItselfIsNeverRecharged()
    {
        await IngestAsync(Reading("COL-C", Start, battery: 10));
        Low(await BatteryAfterAsync("COL-A", "LowBattery"));

        foreach (var scenario in new[] { "Normal", "BoundaryBreach", "Normal", "Offline", "Normal" })
        {
            Assert.InRange(await BatteryAfterAsync("COL-C", scenario), 9.5, 10);
        }

        Low((await CollarAsync(ColA)).LastBatteryPercent!.Value);
    }

    [Fact]
    public async Task ARechargeThatCouldNotBeStoredIsStillOwed()
    {
        Low(await BatteryAfterAsync("COL-A", "LowBattery"));
        await SqlAsync("CREATE TRIGGER boom BEFORE INSERT ON Telemetry BEGIN SELECT RAISE(ABORT, 'boom'); END");
        Clock.Now = Clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.InternalServerError, (await ScenarioAsync("COL-A", "Normal")).StatusCode);
        Low((await CollarAsync(ColA)).LastBatteryPercent!.Value);
        await SqlAsync("DROP TRIGGER boom");

        Clock.Now = Start.AddMinutes(5);
        await StartAsync();
        await CyclesAsync(2);
        await StopAsync();

        Recharged((await CollarAsync(ColA)).LastBatteryPercent!.Value);
    }

    /// <summary>A second report for the same instant is discarded, so it delivers nothing.</summary>
    [Fact]
    public async Task ARechargeThatWasDiscardedAsADuplicateIsStillOwed()
    {
        Low(await BatteryAfterAsync("COL-A", "LowBattery"));
        Assert.Equal(HttpStatusCode.OK, (await ScenarioAsync("COL-A", "Normal")).StatusCode);
        Low((await CollarAsync(ColA)).LastBatteryPercent!.Value);

        Recharged(await BatteryAfterAsync("COL-A", "Normal"));
    }

    [Fact]
    public async Task ACancelledRequestDoesNotLoseTheRecharge()
    {
        Low(await BatteryAfterAsync("COL-A", "LowBattery"));
        Low(await BatteryAfterAsync("COL-A", "Offline"));

        // Cancelled as the report is being made, after the scenario has already changed.
        using var cancel = new CancellationTokenSource();
        Clock.OnRead = cancel.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Simulator.SetScenarioAsync("COL-A", SimulatorScenario.Normal, cancel.Token));
        Clock.OnRead = null;
        Low((await CollarAsync(ColA)).LastBatteryPercent!.Value);

        Recharged(await BatteryAfterAsync("COL-A", "Normal"));
    }

    /// <summary>
    /// A position is placed from whoever wears the collar when it is read, but stored against whoever
    /// wore it at the time stamped on it. A change between the two must not mix them.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Rule", "BR-004")]
    public async Task AReadingPlacedForOneWearerIsNeverStoredAgainstAnother(bool movedToAnother)
    {
        var revision = await RevisionAsync();

        // The collar changes hands just after the simulator takes the time, before it reads who wears it.
        Clock.OnRead = () =>
        {
            Clock.OnRead = null;
            using var context = Context();
            var at = Clock.Now.AddSeconds(1);
            foreach (var held in context.DeviceAssignments.Where(a => a.EndedAt == null).ToList())
            {
                held.End(at);
            }

            context.SaveChanges();
            if (movedToAnother)
            {
                context.Add(new DeviceAssignment(ColA, B, at));
                context.SaveChanges();
            }
        };
        await Simulator.SetScenarioAsync("COL-A", SimulatorScenario.Normal, Token);

        Assert.Empty(await ReadingsAsync());
        Assert.Null((await AnimalAsync(A)).LastLatitude);
        Assert.Equal(revision, await RevisionAsync());

        Clock.Now = Start.AddMinutes(1);
        await Simulator.SetScenarioAsync("COL-A", SimulatorScenario.Normal, Token);
        Assert.Equal(movedToAnother ? B : null, Assert.Single(await ReadingsAsync()).LivestockId);
    }

    [Fact]
    public async Task ABreachReportsOutsideThePaddockAndNormalWalksBackIn()
    {
        Assert.Equal(HttpStatusCode.OK, (await ScenarioAsync("COL-A", "BoundaryBreach")).StatusCode);

        var outside = Assert.Single(await ReadingsAsync());
        Assert.True(outside.Latitude > -37, $"{outside.Latitude} is not north of the paddock");
        Assert.Equal((long?)A, outside.LivestockId);

        for (var i = 1; i <= 20; i++)
        {
            Clock.Now = Start.AddMinutes(i);
            await ScenarioAsync("COL-A", "Normal");
        }

        Assert.InRange((await AnimalAsync(A)).LastLatitude!.Value, -37.01, -37);
    }

    [Theory]
    [InlineData("COL-B", "BoundaryBreach", HttpStatusCode.Conflict)]
    [InlineData("COL-9", "LowBattery", HttpStatusCode.NotFound)]
    [InlineData("COL-A", "Explode", HttpStatusCode.BadRequest)]
    [InlineData("COL-A", "1", HttpStatusCode.BadRequest)]
    [InlineData("", "Offline", HttpStatusCode.BadRequest)]
    public async Task AScenarioThatCannotApplyIsRefusedAndChangesNothing(string device, string scenario, HttpStatusCode expected)
    {
        var response = await ScenarioAsync(device, scenario);

        Assert.Equal(expected, response.StatusCode);
        Assert.Empty((await StateAsync()).Scenarios);
        Assert.Empty(await ReadingsAsync());
    }

    /// <summary>Q18: silence is shown as pending until the usual threshold has passed.</summary>
    [Fact]
    [Trait("Rule", "BR-007")]
    public async Task ASilencedCollarIsOfflineOnlyAfterFifteenMinutesWithoutAReading()
    {
        await StartAsync();
        await CyclesAsync(2);
        await ScenarioAsync("COL-A", "Offline");

        for (var minute = 1; minute <= 15; minute++)
        {
            Clock.Tick(TimeSpan.FromMinutes(1));
            await CyclesAsync(2 + minute);
        }

        var pending = Assert.Single((await StateAsync()).Scenarios);
        Assert.Equal(("COL-A", "Offline", Start.AddMinutes(15), true),
            (pending.DeviceIdentifier, pending.Scenario, pending.OfflineAt, pending.IsPending));
        Assert.Equal("Online", await StatusAsync(ColA));

        Clock.Tick(TimeSpan.FromSeconds(1));
        await CyclesAsync(18);

        Assert.False(Assert.Single((await StateAsync()).Scenarios).IsPending);
        Assert.Equal(("Offline", "Online"), (await StatusAsync(ColA), await StatusAsync(ColC)));
        Assert.Equal(Start, (await CollarAsync(ColA)).LastReceivedAt); // nothing was rewritten

        await ScenarioAsync("COL-A", "Normal");
        Assert.Equal("Online", await StatusAsync(ColA));
        await StopAsync();

        async Task<string> StatusAsync(long collar) =>
            (await Client.GetFromJsonAsync<Features.Devices.DeviceDetailResponse>($"/api/v1/devices/{collar}", Token))!.Connectivity;
    }

    [Fact]
    public async Task NormalMovementStaysInsideTheAssignedPaddock()
    {
        await StartAsync();
        await CyclesAsync(2);
        for (var i = 1; i <= 40; i++)
        {
            Clock.Tick(TimeSpan.FromSeconds(30));
            await CyclesAsync(2 + (2 * i));
        }

        await StopAsync();

        var readings = await ReadingsAsync();
        Assert.Equal(82, readings.Count);
        Assert.All(readings, t =>
        {
            Assert.InRange(t.Latitude, -37.01, -37);
            Assert.InRange(t.Longitude, 145, 145.01);
        });
        Assert.True(readings.Where(t => t.DeviceId == ColA).Select(t => t.Latitude).Distinct().Count() > 30);
    }

    [Theory]
    [InlineData("Development", "true")]
    [InlineData("Production", "true")] // the usual deployed setting
    public async Task WhereWritesAreNotAllowedTheCommandsAreRefused(string environment, string readOnly)
    {
        using var factory = new ApiFactory();
        var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ReadOnly:Enabled", readOnly);
        });
        using var client = host.CreateClient();
        await using (var context = new PastureTrackDbContext(
            Options(factory.DatabasePath)))
        {
            await context.Database.MigrateAsync(Token);
        }

        foreach (var command in new[] { "start", "stop", "scenarios", "telemetry" })
        {
            var response = await client.PostAsJsonAsync($"/api/v1/simulator/{command}",
                new { intervalSeconds = 5, deviceIdentifier = "COL-A", scenario = "Offline" }, Token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        var state = await client.GetFromJsonAsync<SimulatorResponse>("/api/v1/simulator", Token);
        Assert.False(state!.Running);
        var capabilities = await client.GetFromJsonAsync<CapabilitiesResponse>("/api/v1/capabilities", Token);
        Assert.False(capabilities!.SimulatorControl);
    }

    private static DbContextOptions<PastureTrackDbContext> Options(string path)
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(path);
        return options.Options;
    }

    [Fact]
    public async Task LocalDevelopmentMayControlIt() =>
        Assert.True((await Client.GetFromJsonAsync<CapabilitiesResponse>("/api/v1/capabilities", Token))!.SimulatorControl);
}
