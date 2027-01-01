using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Assignments;

/// <summary>
/// Reads who wore what, and when (FR-023). Archived animals are included, and nothing here changes
/// an assignment.
/// </summary>
public sealed class GetAssignmentHistoryHandler(PastureTrackDbContext context)
{
    /// <summary>Null when there is no such animal or collar.</summary>
    public async Task<AssignmentHistoryResponse?> HandleAsync(
        AssignmentHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // The subject, the total and the page must describe the same data.
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);

        var subject = query.LivestockId is { } livestockId
            ? await context.Livestock.Where(a => a.Id == livestockId)
                .Select(a => new AssignmentHistorySubject(a.Id, a.Identifier, a.Name, a.ArchivedAt))
                .SingleOrDefaultAsync(cancellationToken)
            : await context.Devices.Where(d => d.Id == query.DeviceId)
                .Select(d => new AssignmentHistorySubject(d.Id, d.DeviceIdentifier, d.Label, null))
                .SingleOrDefaultAsync(cancellationToken);
        if (subject is null)
        {
            return null;
        }

        var assignments = query.LivestockId is { } animal
            ? context.DeviceAssignments.Where(a => a.LivestockId == animal)
            : context.DeviceAssignments.Where(a => a.DeviceId == query.DeviceId);
        var total = await assignments.CountAsync(cancellationToken);

        // One query for the page and both parties. Periods do not overlap, so the start orders them;
        // the key settles it if two ever start together.
        var items = await (
            from assignment in assignments
                .OrderByDescending(a => a.StartedAt)
                .ThenByDescending(a => a.Id)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
            join wearer in context.Livestock on assignment.LivestockId equals wearer.Id
            join collar in context.Devices on assignment.DeviceId equals collar.Id
            orderby assignment.StartedAt descending, assignment.Id descending
            select new AssignmentHistoryItem(
                assignment.Id,
                wearer.Id,
                wearer.Identifier,
                wearer.Name,
                collar.Id,
                collar.DeviceIdentifier,
                collar.Label,
                assignment.StartedAt,
                assignment.EndedAt))
            .ToListAsync(cancellationToken);

        var timeZone = await context.Farms.Select(f => f.TimeZoneId).SingleAsync(cancellationToken);

        return new AssignmentHistoryResponse(subject, timeZone, items, query.Page, query.PageSize, total);
    }
}
