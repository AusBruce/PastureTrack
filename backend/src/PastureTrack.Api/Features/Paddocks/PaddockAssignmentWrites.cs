using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Alerts;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Paddocks;

public enum PaddockAssignmentOutcome
{
    Done,
    PaddockNotFound,
    PaddockRetired,
    Refused,
    TimeConflict,
}

public sealed record PaddockAssignmentResult(
    PaddockAssignmentOutcome Outcome,
    PaddockAssigned? Assigned = null,
    PaddockAssignmentsEnded? Ended = null,
    IReadOnlyList<PaddockRefusal>? Refusals = null);

/// <summary>
/// Moves animals between paddocks, all of them or none. Each write holds the database's write lock
/// from its first read to its commit (BR-005, BR-011).
/// </summary>
public sealed class PaddockAssignmentWrites(
    SqliteTransactionRunner transactions, TimeProvider clock, IOptions<MonitoringSettings> settings)
{
    /// <summary>
    /// An animal already in the paddock is left alone, whatever the caller expected: nothing is
    /// written for it, so a repeated request does no harm. Any other must be where the caller saw it.
    /// </summary>
    public Task<PaddockAssignmentResult> AssignAsync(PaddockMoves moves, CancellationToken cancellationToken) =>
        transactions.RunAsync(
            async (context, token) =>
            {
                var paddock = await context.Paddocks.SingleOrDefaultAsync(p => p.Id == moves.PaddockId, token);
                if (paddock is null)
                {
                    return new PaddockAssignmentResult(PaddockAssignmentOutcome.PaddockNotFound);
                }

                if (paddock.RetiredAt is not null)
                {
                    return new PaddockAssignmentResult(PaddockAssignmentOutcome.PaddockRetired);
                }

                long[] ids = [.. moves.Animals.Select(m => m.LivestockId)];
                var animals = await context.Livestock.Where(a => ids.Contains(a.Id))
                    .ToDictionaryAsync(a => a.Id, token);
                var current = await context.PaddockAssignments
                    .Where(a => a.EndedAt == null && ids.Contains(a.LivestockId))
                    .ToDictionaryAsync(a => a.LivestockId, token);

                var refused = new List<PaddockRefusal>();
                var unchanged = new List<long>();
                var moving = new List<Domain.Livestock>();
                foreach (var move in moves.Animals)
                {
                    var held = current.GetValueOrDefault(move.LivestockId);
                    if (!animals.TryGetValue(move.LivestockId, out var animal))
                    {
                        refused.Add(new(move.LivestockId, null, "NotFound"));
                    }
                    else if (animal.ArchivedAt is not null)
                    {
                        refused.Add(new(move.LivestockId, null, "Archived"));
                    }
                    else if (held?.PaddockId == paddock.Id)
                    {
                        unchanged.Add(animal.Id);
                    }
                    else if (held?.Id != move.ExpectedAssignmentId)
                    {
                        refused.Add(new(move.LivestockId, null, "Changed"));
                    }
                    else
                    {
                        moving.Add(animal);
                    }
                }

                if (refused.Count > 0)
                {
                    return new PaddockAssignmentResult(PaddockAssignmentOutcome.Refused, Refusals: refused);
                }

                if (moving.Count == 0)
                {
                    return new PaddockAssignmentResult(
                        PaddockAssignmentOutcome.Done, Assigned: new([], unchanged));
                }

                // One time for all: each old assignment ends as its new one starts.
                var at = clock.GetUtcNow().UtcDateTime;
                long[] movingIds = [.. moving.Select(a => a.Id)];
                // The server's clock has stepped back behind an animal's history.
                if (await context.PaddockAssignments.AnyAsync(
                    a => movingIds.Contains(a.LivestockId)
                        && (a.EndedAt > at || (a.EndedAt == null && a.StartedAt >= at)),
                    token))
                {
                    return new PaddockAssignmentResult(PaddockAssignmentOutcome.TimeConflict);
                }

                foreach (var animal in moving)
                {
                    current.GetValueOrDefault(animal.Id)?.End(at);
                }

                // Saved first, so that no animal has two open rows while the new ones go in.
                await context.SaveChangesAsync(token);

                var farm = await context.Farms.SingleAsync(f => f.Id == paddock.FarmId, token);
                var revision = farm.NextLiveRevision();
                var started = new List<PaddockAssignment>(moving.Count);
                foreach (var animal in moving)
                {
                    animal.RecordPaddockChange(revision);
                    started.Add(new PaddockAssignment(paddock.Id, animal.Id, at));
                }

                context.PaddockAssignments.AddRange(started);
                await context.SaveChangesAsync(token);

                // AC-009.5.
                await BreachEvaluation.ReevaluateAsync(
                    context, movingIds, at, settings.Value.LocationFreshness, token);
                return new PaddockAssignmentResult(
                    PaddockAssignmentOutcome.Done,
                    Assigned: new([.. started.Select(PaddockAssignmentResponse.From)], unchanged));
            },
            cancellationToken);

    /// <summary>Takes animals out of their paddocks. The rows stay, with the time they ended.</summary>
    public Task<PaddockAssignmentResult> EndAsync(
        IReadOnlyList<long> assignmentIds, CancellationToken cancellationToken) =>
        transactions.RunAsync(
            async (context, token) =>
            {
                var found = await context.PaddockAssignments.Where(a => assignmentIds.Contains(a.Id))
                    .ToDictionaryAsync(a => a.Id, token);

                var refused = new List<PaddockRefusal>();
                foreach (var id in assignmentIds)
                {
                    if (!found.TryGetValue(id, out var assignment))
                    {
                        refused.Add(new(null, id, "NotFound"));
                    }
                    else if (assignment.EndedAt is not null)
                    {
                        refused.Add(new(assignment.LivestockId, id, "Ended"));
                    }
                }

                if (refused.Count > 0)
                {
                    return new PaddockAssignmentResult(PaddockAssignmentOutcome.Refused, Refusals: refused);
                }

                var at = clock.GetUtcNow().UtcDateTime;
                if (found.Values.Any(a => a.StartedAt >= at))
                {
                    return new PaddockAssignmentResult(PaddockAssignmentOutcome.TimeConflict);
                }

                long[] livestockIds = [.. found.Values.Select(a => a.LivestockId)];
                var animals = await context.Livestock.Where(a => livestockIds.Contains(a.Id)).ToListAsync(token);
                var farm = await context.Farms.SingleAsync(f => f.Id == animals[0].FarmId, token);
                var revision = farm.NextLiveRevision();
                foreach (var assignment in found.Values)
                {
                    assignment.End(at);
                }

                foreach (var animal in animals)
                {
                    animal.RecordPaddockChange(revision);
                }

                // AC-009.5: with no paddock there is nothing to be outside, wherever the animal is.
                var ledger = await AlertLedger.OpenAsync(context, livestockIds, [], token);
                foreach (var id in livestockIds)
                {
                    ledger.Judge(AlertType.BoundaryBreach, id, false, at);
                }

                await ledger.SaveAsync(token);
                return new PaddockAssignmentResult(
                    PaddockAssignmentOutcome.Done,
                    Ended: new([.. assignmentIds.Select(id => PaddockAssignmentResponse.From(found[id]))]));
            },
            cancellationToken);
}
