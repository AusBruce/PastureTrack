using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Livestock;

/// <summary>Reads one animal, archived or not, with its current assignments, location and alerts.</summary>
public sealed class GetLivestockHandler(
    PastureTrackDbContext context, TimeProvider clock, IOptions<MonitoringSettings> settings)
{
    /// <summary>Null when there is no such animal.</summary>
    public async Task<LivestockDetailResponse?> HandleAsync(long id, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime; // read once, so that every rule judges the same instant

        // The status, location and alerts must describe the same data.
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);

        // The partial unique indexes allow one current assignment of each kind, so this is one row.
        var animal = await (
            from a in context.Livestock.Where(l => l.Id == id)
            join farm in context.Farms on a.FarmId equals farm.Id
            join worn in context.DeviceAssignments.Where(x => x.EndedAt == null)
                on a.Id equals worn.LivestockId into currentCollar
            from worn in currentCollar.DefaultIfEmpty()
            join device in context.Devices on worn.DeviceId equals device.Id into devices
            from device in devices.DefaultIfEmpty()
            join placed in context.PaddockAssignments.Where(x => x.EndedAt == null)
                on a.Id equals placed.LivestockId into currentPaddock
            from placed in currentPaddock.DefaultIfEmpty()
            join paddock in context.Paddocks on placed.PaddockId equals paddock.Id into paddocks
            from paddock in paddocks.DefaultIfEmpty()
            select new
            {
                a.Id,
                a.Identifier,
                a.Name,
                a.Type,
                a.ArchivedAt,
                a.Version,
                a.LocationStale,
                farm.TimeZoneId,
                farm.OfflineMinutes,
                PaddockId = (long?)paddock.Id,
                PaddockName = paddock.Name,
                PaddockAssignmentId = (long?)placed.Id,
                DeviceId = (long?)device.Id,
                device.DeviceIdentifier,
                device.Label,
                device.LastBatteryPercent,
                device.LastReceivedAt,
                AssignedAt = (DateTime?)worn.StartedAt,
                AssignmentId = (long?)worn.Id,
            }).AsNoTracking().SingleOrDefaultAsync(cancellationToken);

        if (animal is null)
        {
            return null;
        }

        // BR-004: a reading belongs to whoever wore the collar when it was recorded, which was fixed
        // when it was stored. The collar's own last position may be a previous wearer's.
        var reading = await context.Telemetry
            .Where(t => t.LivestockId == id)
            .OrderByDescending(t => t.RecordedAt)
            .ThenByDescending(t => t.ReceivedAt)
            .ThenByDescending(t => t.Id)
            .Select(t => new { t.DeviceId, t.Latitude, t.Longitude, t.RecordedAt })
            .FirstOrDefaultAsync(cancellationToken);

        var alerts = await context.Alerts
            .Where(a => a.LivestockId == id && a.ResolvedAt == null)
            .OrderByDescending(a => a.RaisedAt)
            .ThenByDescending(a => a.Id)
            .Select(a => new { a.Id, a.Type, a.RaisedAt, a.AcknowledgedAt })
            .ToListAsync(cancellationToken);

        var cutoff = ConnectivityPolicy.Cutoff(now, animal.OfflineMinutes);
        var status = CollarConnectivity.StatusOf(
            animal.DeviceId is not null, animal.LastReceivedAt, animal.AssignedAt, cutoff);
        Connectivity? connectivity = animal.DeviceId is null
            ? null
            : ConnectivityPolicy.StatusOf(animal.LastReceivedAt, animal.AssignedAt, cutoff);

        // BR-013: current only if the collar worn now recorded it, recently, and is still heard from.
        var location = reading is null
            ? null
            : new LivestockLocation(
                reading.Latitude,
                reading.Longitude,
                reading.RecordedAt,
                IsStale: reading.DeviceId != animal.DeviceId
                    || LocationPolicy.IsStale(animal.LocationStale, connectivity, reading.RecordedAt,
                        animal.AssignedAt, now, settings.Value.LocationFreshness));

        return new LivestockDetailResponse(
            animal.Id,
            animal.Identifier,
            animal.Name,
            animal.Type.ToString(),
            animal.ArchivedAt,
            animal.Version,
            animal.TimeZoneId,
            animal.PaddockId is { } paddockId ? new LivestockPaddock(paddockId, animal.PaddockName!, animal.PaddockAssignmentId!.Value) : null,
            animal.DeviceId is { } deviceId
                ? new LivestockCollar(
                    deviceId,
                    animal.DeviceIdentifier!,
                    status,
                    animal.LastBatteryPercent,
                    animal.LastReceivedAt,
                    animal.AssignmentId!.Value,
                    animal.Label)
                : null,
            location,
            [.. alerts.Select(a => new LivestockAlert(a.Id, a.Type.ToString(), a.RaisedAt, a.AcknowledgedAt))]);
    }
}
