using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Devices;

/// <summary>Reads one collar, with its current wearer and where it last reported from.</summary>
public sealed class GetDeviceHandler(PastureTrackDbContext context, TimeProvider clock)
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
            // BR-013. Offline is stale. So is a position that was marked stale on the animal it was
            // recorded for, until a newer one replaces it: hearing from the collar again is not enough.
            // Nothing can show a position to be current while Q3 is open.
            var stale = connectivity == Connectivity.Offline || await (
                from reading in context.Telemetry
                where reading.DeviceId == id && reading.RecordedAt == recordedAt
                join animal in context.Livestock on reading.LivestockId equals (long?)animal.Id
                where animal.LocationStale && animal.LastLocationRecordedAt == recordedAt
                select animal.Id).AnyAsync(cancellationToken);
            location = new DeviceLocation(latitude, longitude, recordedAt, stale ? "Stale" : "Unknown");
        }

        return new DeviceDetailResponse(
            row.Id,
            row.Identifier,
            row.Wearer(),
            row.BatteryPercent,
            row.IsLow(farm.LowBatteryPercent),
            connectivity.ToString(),
            row.LastReceivedAt,
            location,
            farm.TimeZoneId);
    }
}
