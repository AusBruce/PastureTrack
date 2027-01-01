using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Livestock;

/// <summary>
/// What the caller was shown when they confirmed. A missing assignment or paddock means that the
/// animal had none, so leaving one out can never end it unseen.
/// </summary>
/// <param name="Version">Version of the record that was read.</param>
/// <param name="ExpectedAssignmentId">The collar assignment shown, or null.</param>
/// <param name="ExpectedPaddockId">The paddock shown, or null.</param>
public sealed record ArchiveLivestockRequest(int? Version, long? ExpectedAssignmentId, long? ExpectedPaddockId);

/// <summary>An archived animal.</summary>
/// <param name="Id">Key of the animal.</param>
/// <param name="ArchivedAt">When it was first archived.</param>
public sealed record ArchivedLivestockResponse(long Id, DateTime ArchivedAt);

public enum ArchiveOutcome
{
    Archived,
    NotFound,
    VersionConflict,
    AssignmentChanged,
    TimeConflict,
}

/// <summary>
/// Retires one animal (FR-020). Its collar and paddock assignments end and its own alerts are
/// resolved at the same instant, in one transaction (proposed Q10). Nothing is deleted, and alerts
/// about the collar stay with the collar.
/// </summary>
public sealed class ArchiveLivestockHandler(SqliteTransactionRunner transactions, TimeProvider clock)
{
    public Task<(ArchiveOutcome Outcome, ArchivedLivestockResponse? Animal)> HandleAsync(
        long id, ArchiveLivestockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return transactions.RunAsync<(ArchiveOutcome, ArchivedLivestockResponse?)>(
            async (context, token) =>
            {
                var animal = await context.Livestock.SingleOrDefaultAsync(a => a.Id == id, token);
                if (animal is null)
                {
                    return (ArchiveOutcome.NotFound, null);
                }

                // Repeating the command changes nothing, whatever the caller last saw.
                if (animal.ArchivedAt is { } archivedAt)
                {
                    return (ArchiveOutcome.Archived, new ArchivedLivestockResponse(animal.Id, archivedAt));
                }

                if (animal.Version != request.Version)
                {
                    return (ArchiveOutcome.VersionConflict, null);
                }

                var collar = await context.DeviceAssignments
                    .SingleOrDefaultAsync(a => a.LivestockId == id && a.EndedAt == null, token);
                var paddock = await context.PaddockAssignments
                    .SingleOrDefaultAsync(a => a.LivestockId == id && a.EndedAt == null, token);
                if (collar?.Id != request.ExpectedAssignmentId || paddock?.PaddockId != request.ExpectedPaddockId)
                {
                    return (ArchiveOutcome.AssignmentChanged, null);
                }

                var at = clock.GetUtcNow().UtcDateTime;
                if (at <= collar?.StartedAt || at <= paddock?.StartedAt)
                {
                    return (ArchiveOutcome.TimeConflict, null);
                }

                collar?.End(at);
                paddock?.End(at);

                var alerts = await context.Alerts
                    .Where(a => a.LivestockId == id && a.ResolvedAt == null)
                    .ToListAsync(token);
                alerts.ForEach(alert => alert.Resolve(at));

                var farm = await context.Farms.SingleAsync(f => f.Id == animal.FarmId, token);
                animal.Archive(at, farm.NextLiveRevision());
                await context.SaveChangesAsync(token);
                return (ArchiveOutcome.Archived, new ArchivedLivestockResponse(animal.Id, at));
            },
            cancellationToken);
    }
}
