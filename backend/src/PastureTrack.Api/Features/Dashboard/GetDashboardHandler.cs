using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Dashboard;

/// <summary>
/// Counts in the database, without loading records. One database holds one farm, so there is no
/// farm filter.
/// </summary>
public sealed class GetDashboardHandler(PastureTrackDbContext context)
{
    public async Task<DashboardResponse> HandleAsync(CancellationToken cancellationToken)
    {
        // AC-001.2: a write between the two queries must not be visible to the second.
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

        return new DashboardResponse(
            totalLivestock,
            active.Sum(row => row.Count),
            active.Sum(row => row.Unacknowledged),
            new ActiveAlertsByType(
                CountOf(AlertType.BoundaryBreach), CountOf(AlertType.LowBattery), CountOf(AlertType.Offline)));
    }
}
