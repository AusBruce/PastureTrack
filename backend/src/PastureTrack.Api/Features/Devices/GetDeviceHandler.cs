using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Devices;

/// <summary>Reads one collar, with its current wearer and where it last reported from.</summary>
public sealed class GetDeviceHandler(
    PastureTrackDbContext context, TimeProvider clock, IOptions<MonitoringSettings> settings)
{
    /// <summary>Null when there is no such collar.</summary>
    public async Task<DeviceDetailResponse?> HandleAsync(long id, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);
        var row = await context.Current(context.Devices.AsNoTracking().Where(d => d.Id == id))
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var farm = await context.FarmSettingsAsync(cancellationToken);
        var connectivity = ConnectivityPolicy.StatusOf(
            row.LastReceivedAt, row.AssignedAt, ConnectivityPolicy.Cutoff(now, farm.OfflineMinutes));

        DeviceLocation? location = null;
        if (row is { Latitude: { } latitude, Longitude: { } longitude, RecordedAt: { } recordedAt })
        {
            // BR-013. Offline is stale, and stays so until a recent position arrives: hearing from the
            // collar again is not enough, and nor is an old position uploaded late.
            var stale = connectivity == Connectivity.Offline
                || !LocationPolicy.IsCurrent(recordedAt, now, settings.Value.LocationFreshness)
                || await WentSilentSinceAsync(id, recordedAt, farm.OfflineMinutes, cancellationToken)
                || await MarkedStaleAsync(id, recordedAt, cancellationToken);
            location = new DeviceLocation(latitude, longitude, recordedAt, stale ? "Stale" : "Current");
        }

        return new DeviceDetailResponse(
            row.Id,
            row.Identifier,
            row.Label,
            row.Version,
            row.Wearer(),
            row.BatteryPercent,
            row.IsLow(farm.LowBatteryPercent),
            connectivity.ToString(),
            row.LastReceivedAt,
            location,
            farm.TimeZoneId,
            row.AssignmentId);
    }

    /// <summary>
    /// Whether the collar has been offline since it sent the position it still holds. The readings
    /// received afterwards were all recorded earlier, or one of them would hold that place, so
    /// normally there are none.
    /// </summary>
    private async Task<bool> WentSilentSinceAsync(
        long id, DateTime recordedAt, int offlineMinutes, CancellationToken cancellationToken)
    {
        var readings = context.Telemetry.Where(t => t.DeviceId == id);
        var sent = await readings.Where(t => t.RecordedAt == recordedAt)
            .Select(t => (DateTime?)t.ReceivedAt)
            .SingleOrDefaultAsync(cancellationToken);
        if (sent is not { } since)
        {
            return false;
        }

        var later = await readings.Where(t => t.ReceivedAt > since)
            .OrderBy(t => t.ReceivedAt)
            .Select(t => t.ReceivedAt)
            .ToListAsync(cancellationToken);
        return ConnectivityPolicy.WentSilent(since, later, offlineMinutes);
    }

    /// <summary>Whether the position was marked stale on the animal it was recorded for.</summary>
    private Task<bool> MarkedStaleAsync(long id, DateTime recordedAt, CancellationToken cancellationToken) =>
        (from reading in context.Telemetry
         where reading.DeviceId == id && reading.RecordedAt == recordedAt
         join animal in context.Livestock on reading.LivestockId equals (long?)animal.Id
         where animal.LocationStale && animal.LastLocationRecordedAt == recordedAt
         select animal.Id).AnyAsync(cancellationToken);
}
