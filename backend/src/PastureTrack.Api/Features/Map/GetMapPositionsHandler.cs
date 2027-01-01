using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Map;

/// <summary>
/// Reads the position stored on each animal, which only the collar it wears can move (BR-004). It never
/// reads telemetry history or a collar's own position, which may be a previous wearer's.
/// </summary>
public sealed class GetMapPositionsHandler(
    PastureTrackDbContext context, TimeProvider clock, IOptions<MonitoringSettings> settings)
{
    public async Task<MapPositionsResponse> HandleAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime; // read once, so that every animal is judged alike

        // The revision, the count and the positions must describe the same data.
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);
        var farm = await context.Farms
            .Select(f => new { f.DataSetId, f.LiveRevision, f.TimeZoneId, f.OfflineMinutes })
            .SingleOrDefaultAsync(cancellationToken);

        // The partial unique index allows one active collar assignment, so this is one row per animal.
        var animals = await (
            from a in context.Livestock.Where(l => l.ArchivedAt == null)
            join worn in context.DeviceAssignments.Where(x => x.EndedAt == null)
                on a.Id equals worn.LivestockId into current
            from worn in current.DefaultIfEmpty()
            join device in context.Devices on worn.DeviceId equals device.Id into devices
            from device in devices.DefaultIfEmpty()
            orderby a.NormalisedIdentifier
            select new
            {
                a.Id,
                a.Identifier,
                a.Name,
                a.Type,
                a.LastLatitude,
                a.LastLongitude,
                a.LastLocationRecordedAt,
                a.LocationStale,
                a.LiveRevision,
                AssignedAt = (DateTime?)worn.StartedAt,
                device.DeviceIdentifier,
                device.LastReceivedAt,
            }).AsNoTracking().ToListAsync(cancellationToken);

        var offlineMinutes = farm?.OfflineMinutes ?? Farm.DefaultOfflineMinutes;
        var cutoff = ConnectivityPolicy.Cutoff(now, offlineMinutes);
        var freshness = settings.Value.LocationFreshness;

        var items = new List<MapPosition>(animals.Count);
        foreach (var animal in animals)
        {
            // No position, no marker: coordinates are never made up (AC-003.4, BR-013).
            if (animal is not { LastLatitude: { } latitude, LastLongitude: { } longitude, LastLocationRecordedAt: { } recordedAt })
            {
                continue;
            }

            Connectivity? connectivity = animal.AssignedAt is null
                ? null
                : ConnectivityPolicy.StatusOf(animal.LastReceivedAt, animal.AssignedAt, cutoff);
            items.Add(new MapPosition(
                animal.Id,
                animal.Identifier,
                animal.Name,
                animal.Type.ToString(),
                latitude,
                longitude,
                recordedAt,
                LocationPolicy.IsStale(animal.LocationStale, connectivity, recordedAt, animal.AssignedAt, now, freshness),
                CollarConnectivity.StatusOf(
                    animal.AssignedAt is not null, animal.LastReceivedAt, animal.AssignedAt, cutoff),
                animal.AssignedAt is null ? null : animal.DeviceIdentifier,
                animal.LiveRevision));
        }

        return new MapPositionsResponse(
            farm?.DataSetId ?? "",
            farm?.LiveRevision ?? 0,
            farm?.TimeZoneId ?? "UTC",
            now,
            settings.Value.LocationFreshnessMinutes,
            animals.Count,
            animals.Count - items.Count,
            items);
    }
}
