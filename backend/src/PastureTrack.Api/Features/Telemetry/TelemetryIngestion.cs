using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Alerts;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Telemetry;

/// <summary>What became of a batch.</summary>
/// <param name="Accepted">Readings stored.</param>
/// <param name="Duplicates">Readings already held with the same payload.</param>
/// <param name="Conflicts">Readings already held with a different payload. The first is kept.</param>
/// <param name="Rejected">Readings that failed a check (AC-010.4).</param>
public sealed record IngestionResult(int Accepted, int Duplicates, int Conflicts, int Rejected);

/// <summary>
/// The one way telemetry enters. It is called in process by the simulator; there is no HTTP endpoint.
/// A batch is one write transaction: BEGIN IMMEDIATE takes the lock before anything is read, so an
/// assignment cannot change, and a duplicate cannot appear, between the checks and the inserts.
/// </summary>
public sealed partial class TelemetryIngestion(
    SqliteTransactionRunner transactions,
    TimeProvider clock,
    IOptions<MonitoringSettings> settings,
    ILogger<TelemetryIngestion> logger)
{
    /// <summary>Bounds how long one transaction holds the write lock.</summary>
    public const int MaxBatchSize = 1000;

    private sealed record Refusal(string? Device, DateTime RecordedAt, TelemetryRejection Reason);

    private sealed record Clash(string Device, DateTime RecordedAt);

    private sealed record Outcome(int Accepted, int Duplicates, List<Refusal> Refused, List<Clash> Conflicts);

    public async Task<IngestionResult> IngestAsync(
        IReadOnlyList<TelemetryReading> batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batch.Count, MaxBatchSize, nameof(batch));

        var outcome = await transactions.RunAsync(
            (context, token) => ApplyAsync(context, batch, token), cancellationToken);

        // Logged after the commit, so that a retried attempt is not reported twice. No positions.
        foreach (var refusal in outcome.Refused)
        {
            ReadingRejected(refusal.Device, refusal.RecordedAt, refusal.Reason);
        }

        foreach (var clash in outcome.Conflicts)
        {
            ConflictingDuplicate(clash.Device, clash.RecordedAt);
        }

        return new IngestionResult(
            outcome.Accepted, outcome.Duplicates, outcome.Conflicts.Count, outcome.Refused.Count);
    }

    private async Task<Outcome> ApplyAsync(
        PastureTrackDbContext context, IReadOnlyList<TelemetryReading> batch, CancellationToken cancellationToken)
    {
        // Read once, under the lock: the time of receipt, and what "too far ahead" is judged against.
        var now = clock.GetUtcNow().UtcDateTime;
        var refused = new List<Refusal>();
        var conflicts = new List<Clash>();
        var duplicates = 0;

        var valid = new List<(string Name, TelemetryReading Reading)>(batch.Count);
        foreach (var reading in batch)
        {
            if (TelemetryValidation.Check(reading, now, settings.Value.FutureTolerance) is { } reason)
            {
                refused.Add(new Refusal(reading.DeviceIdentifier, reading.RecordedAt, reason));
                continue;
            }

            valid.Add((BusinessIdentifier.Parse(reading.DeviceIdentifier).Normalised, reading));
        }

        var names = valid.Select(v => v.Name).Distinct().ToList();
        var devices = await context.Devices
            .Where(d => names.Contains(d.NormalisedIdentifier))
            .ToDictionaryAsync(d => d.NormalisedIdentifier, cancellationToken);

        // The first of each collar and time wins, within the batch as against what is stored.
        var fresh = new Dictionary<(long Device, DateTime At), TelemetryReading>();
        foreach (var (name, reading) in valid)
        {
            // BR-002: an unknown identifier never creates a collar.
            if (!devices.TryGetValue(name, out var device))
            {
                refused.Add(new Refusal(reading.DeviceIdentifier, reading.RecordedAt, TelemetryRejection.UnknownDevice));
            }
            else if (!fresh.TryAdd((device.Id, reading.RecordedAt), reading))
            {
                var first = fresh[(device.Id, reading.RecordedAt)];
                Repeated(device, reading, first.Latitude, first.Longitude, first.BatteryPercent);
            }
        }

        var ids = fresh.Keys.Select(k => k.Device).Distinct().ToList();
        var times = fresh.Keys.Select(k => k.At).Distinct().ToList();
        var stored = await context.Telemetry.AsNoTracking()
            .Where(t => ids.Contains(t.DeviceId) && times.Contains(t.RecordedAt))
            .ToListAsync(cancellationToken);
        foreach (var held in stored)
        {
            if (fresh.Remove((held.DeviceId, held.RecordedAt), out var again))
            {
                var device = devices.Values.Single(d => d.Id == held.DeviceId);
                Repeated(device, again, held.Latitude, held.Longitude, held.BatteryPercent);
            }
        }

        if (fresh.Count == 0)
        {
            // Nothing is written, so nothing about live state changed and the revision stays.
            return new Outcome(0, duplicates, refused, conflicts);
        }

        await StoreAsync(context, devices.Values.ToDictionary(d => d.Id), fresh, refused, now, cancellationToken);
        return new Outcome(fresh.Count, duplicates, refused, conflicts);

        void Repeated(Device device, TelemetryReading reading, double latitude, double longitude, double battery)
        {
            if (reading.Latitude == latitude && reading.Longitude == longitude && reading.BatteryPercent == battery)
            {
                duplicates++;
            }
            else
            {
                conflicts.Add(new Clash(device.DeviceIdentifier, reading.RecordedAt));
            }
        }
    }

    private async Task StoreAsync(
        PastureTrackDbContext context,
        Dictionary<long, Device> devices,
        Dictionary<(long Device, DateTime At), TelemetryReading> fresh,
        List<Refusal> refused,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var ids = fresh.Keys.Select(k => k.Device).Distinct().ToList();
        var earliest = fresh.Keys.Min(k => k.At);

        // Every period that could cover one of these readings, and every open one.
        var periods = (await context.DeviceAssignments.AsNoTracking()
                .Where(a => ids.Contains(a.DeviceId) && (a.EndedAt == null || a.EndedAt > earliest))
                .ToListAsync(cancellationToken))
            .ToLookup(a => a.DeviceId);

        // Judged here, under the write lock, where no assignment can change before the insert.
        foreach (var ((deviceId, recordedAt), incoming) in fresh.ToList())
        {
            if (incoming.MadeFor is { } owner
                && owner.LivestockId != DeviceAssignment.WearerAt(periods[deviceId], recordedAt))
            {
                fresh.Remove((deviceId, recordedAt));
                refused.Add(new Refusal(incoming.DeviceIdentifier, recordedAt, TelemetryRejection.WearerChanged));
            }
        }

        if (fresh.Count == 0)
        {
            return;
        }

        var worn = periods.SelectMany(p => p).Where(a => a.EndedAt == null).Select(a => a.LivestockId).ToList();
        var animals = await context.Livestock
            .Where(l => worn.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);

        var farm = await context.Farms.SingleAsync(cancellationToken);
        var revision = farm.NextLiveRevision();

        // Alerts change with the readings that show them to have changed, or not at all.
        var wearers = animals.Keys.ToList();
        var ledger = await AlertLedger.OpenAsync(context, wearers, ids, cancellationToken);
        var expected = await ExpectedPaddocks.ReadAsync(context, wearers, cancellationToken);

        foreach (var ((deviceId, recordedAt), incoming) in fresh.OrderBy(f => f.Key.At))
        {
            // BR-004: whoever wore the collar when the reading was recorded, fixed from now on.
            var wearer = DeviceAssignment.WearerAt(periods[deviceId], recordedAt);
            var position = new GeoCoordinate(incoming.Latitude, incoming.Longitude);
            var reading = new Domain.Telemetry(deviceId, wearer, position, incoming.BatteryPercent, recordedAt, now);
            context.Telemetry.Add(reading);

            // The collar is heard from, however old the reading (BR-007).
            ledger.Judge(AlertType.Offline, deviceId, false, now);
            if (devices[deviceId].RecordReading(reading))
            {
                ledger.Judge(AlertType.LowBattery, deviceId,
                    BatteryPolicy.IsLow(reading.BatteryPercent, farm.LowBatteryPercent), now);
            }

            // Only the assignment that is still open moves an animal. An archived animal has none,
            // and is checked again so that nothing can return it to monitoring.
            var open = periods[deviceId].SingleOrDefault(a => a.EndedAt == null);
            if (open is not null && open.Covers(recordedAt)
                && animals.TryGetValue(open.LivestockId, out var animal) && animal.ArchivedAt is null)
            {
                var current = LocationPolicy.IsCurrent(recordedAt, now, settings.Value.LocationFreshness);
                if (animal.ApplyLocation(position, recordedAt, revision, current))
                {
                    // BR-008: only a position that says where the animal is now raises or resolves.
                    ledger.Judge(AlertType.BoundaryBreach, animal.Id,
                        expected.Breaching(animal.Id, current ? position : null), now);
                }
            }
        }

        await ledger.SaveAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "Telemetry rejected: device {Device}, recorded {RecordedAt}, reason {Reason}.")]
    private partial void ReadingRejected(string? device, DateTime recordedAt, TelemetryRejection reason);

    [LoggerMessage(LogLevel.Warning,
        "Telemetry conflicts with a stored reading and was discarded: device {Device}, recorded {RecordedAt}.")]
    private partial void ConflictingDuplicate(string device, DateTime recordedAt);
}
