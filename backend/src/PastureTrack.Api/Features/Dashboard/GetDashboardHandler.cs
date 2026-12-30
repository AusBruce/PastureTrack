using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Dashboard;

/// <summary>
/// Counts in the database, without loading records. One database holds one farm, so there is no
/// farm filter.
/// </summary>
public sealed class GetDashboardHandler(PastureTrackDbContext context, TimeProvider clock)
{
    public async Task<DashboardResponse> HandleAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime; // read once, so that every collar is judged alike

        // AC-001.2: a write between the queries must not be visible to the later ones.
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);

        var totalLivestock = await context.Livestock
            .CountAsync(animal => animal.ArchivedAt == null, cancellationToken);

        // BR-014: an acknowledged alert stays active until it is resolved.
        var active = await context.Alerts
            .Where(alert => alert.ResolvedAt == null)
            .GroupBy(alert => alert.Type)
            .Select(group => new
            {
                Type = group.Key,
                Count = group.Count(),
                Unacknowledged = group.Count(alert => alert.AcknowledgedAt == null),
            })
            .ToListAsync(cancellationToken);

        int CountOf(AlertType type) => active.Where(row => row.Type == type).Sum(row => row.Count);

        var deviceHealth = await DeviceHealthAsync(now, cancellationToken);

        return new DashboardResponse(
            totalLivestock,
            active.Sum(row => row.Count),
            active.Sum(row => row.Unacknowledged),
            new ActiveAlertsByType(
                CountOf(AlertType.BoundaryBreach), CountOf(AlertType.LowBattery), CountOf(AlertType.Offline)),
            deviceHealth);
    }

    /// <summary>Current collar state, from the latest values held on each collar, not from alerts.</summary>
    private async Task<DeviceHealth> DeviceHealthAsync(DateTime now, CancellationToken cancellationToken)
    {
        var farm = await context.Farms
            .Select(f => new { f.LowBatteryPercent, f.OfflineMinutes })
            .SingleOrDefaultAsync(cancellationToken);
        var lowBelow = farm?.LowBatteryPercent ?? Farm.DefaultLowBatteryPercent;
        var cutoff = ConnectivityPolicy.Cutoff(now, farm?.OfflineMinutes ?? Farm.DefaultOfflineMinutes);

        // These predicates restate BatteryPolicy and ConnectivityPolicy, which SQL cannot call.
        // An unknown (null) battery level is never below the threshold.
        var collars = await context.Devices
            .GroupBy(_ => 1)
            .Select(all => new
            {
                Total = all.Count(),
                Online = all.Count(d => d.LastReceivedAt >= cutoff),
                NeverReported = all.Count(d => d.LastReceivedAt == null),
                LowBattery = all.Count(d => d.LastBatteryPercent < lowBelow),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (collars is null)
        {
            return new DeviceHealth(0, 0, 0, 0, 0);
        }

        // A7: an assigned collar that never reported is measured from its current assignment.
        var overdue = collars.NeverReported == 0
            ? 0
            : await context.Devices.CountAsync(
                device => device.LastReceivedAt == null && context.DeviceAssignments.Any(
                    a => a.DeviceId == device.Id && a.EndedAt == null && a.StartedAt < cutoff),
                cancellationToken);

        var silent = collars.Total - collars.Online - collars.NeverReported;
        return new DeviceHealth(
            collars.Total, collars.Online, silent + overdue, collars.LowBattery, collars.NeverReported - overdue);
    }
}
