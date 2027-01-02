using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Alerts;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Paddocks;

public enum PaddockOutcome
{
    Done,
    NotFound,
    Retired,
    VersionConflict,
    DuplicateName,
    Occupied,
    FarmMissing,
}

/// <param name="Outcome">What happened.</param>
/// <param name="Paddock">The record after a create or change.</param>
/// <param name="AssignedAnimals">For an occupied paddock, how many animals have to be moved.</param>
public sealed record PaddockResult(
    PaddockOutcome Outcome, PaddockDetail? Paddock = null, int AssignedAnimals = 0);

/// <summary>
/// Creates, changes and retires paddocks. Each write holds the database's write lock from its first
/// read to its commit, so what it checked cannot change before it writes.
/// </summary>
public sealed class PaddockWrites(
    SqliteTransactionRunner transactions, TimeProvider clock, IOptions<MonitoringSettings> settings)
{
    public Task<PaddockResult> CreateAsync(PaddockValues values, CancellationToken cancellationToken) =>
        RefusingDuplicatesAsync(transactions.RunAsync(
            async (context, token) =>
            {
                var farm = await context.Farms.OrderBy(f => f.Id).FirstOrDefaultAsync(token);
                if (farm is null)
                {
                    return new PaddockResult(PaddockOutcome.FarmMissing);
                }

                var paddock = new Paddock(farm.Id, values.Name, values.Boundary);
                context.Paddocks.Add(paddock);
                farm.NextLiveRevision();
                await context.SaveChangesAsync(token);
                return new PaddockResult(PaddockOutcome.Done, PaddockDetail.From(paddock, 0));
            },
            cancellationToken));

    public Task<PaddockResult> ChangeAsync(
        long id, PaddockValues values, int version, CancellationToken cancellationToken) =>
        RefusingDuplicatesAsync(transactions.RunAsync(
            async (context, token) =>
            {
                var paddock = await context.Paddocks.SingleOrDefaultAsync(p => p.Id == id, token);
                if (paddock is null)
                {
                    return new PaddockResult(PaddockOutcome.NotFound);
                }

                if (paddock.RetiredAt is not null)
                {
                    return new PaddockResult(PaddockOutcome.Retired);
                }

                // Checked even when nothing would change: the caller has not seen the current record.
                if (paddock.Version != version)
                {
                    return new PaddockResult(PaddockOutcome.VersionConflict);
                }

                var drawn = paddock.BoundaryJson;
                if (paddock.Revise(values.Name, values.Boundary))
                {
                    (await context.Farms.SingleAsync(f => f.Id == paddock.FarmId, token)).NextLiveRevision();
                    await context.SaveChangesAsync(token);

                    // AC-008.6: the animals expected here are judged against the new boundary.
                    if (paddock.BoundaryJson != drawn)
                    {
                        var expected = await context.CurrentPaddockAssignments()
                            .Where(a => a.PaddockId == id)
                            .Select(a => a.LivestockId)
                            .ToListAsync(token);
                        await BreachEvaluation.ReevaluateAsync(
                            context, expected, clock.GetUtcNow().UtcDateTime, settings.Value.LocationFreshness, token);
                    }
                }

                var assigned = await context.AssignedToAsync(id, token);
                return new PaddockResult(PaddockOutcome.Done, PaddockDetail.From(paddock, assigned));
            },
            cancellationToken));

    /// <summary>
    /// Takes a paddock out of use if nothing is assigned to it (BR-011). Repeating it does nothing.
    /// </summary>
    public Task<PaddockResult> RetireAsync(long id, int version, CancellationToken cancellationToken) =>
        transactions.RunAsync(
            async (context, token) =>
            {
                var paddock = await context.Paddocks.SingleOrDefaultAsync(p => p.Id == id, token);
                if (paddock is null)
                {
                    return new PaddockResult(PaddockOutcome.NotFound);
                }

                if (paddock.RetiredAt is not null)
                {
                    return new PaddockResult(PaddockOutcome.Done);
                }

                if (paddock.Version != version)
                {
                    return new PaddockResult(PaddockOutcome.VersionConflict);
                }

                var assigned = await context.AssignedToAsync(id, token);
                if (assigned > 0)
                {
                    return new PaddockResult(PaddockOutcome.Occupied, AssignedAnimals: assigned);
                }

                paddock.Retire(clock.GetUtcNow().UtcDateTime);
                (await context.Farms.SingleAsync(f => f.Id == paddock.FarmId, token)).NextLiveRevision();
                await context.SaveChangesAsync(token);
                return new PaddockResult(PaddockOutcome.Done);
            },
            cancellationToken);

    /// <summary>The unique index is the only check of a name, so there is no gap between asking and writing.</summary>
    private static async Task<PaddockResult> RefusingDuplicatesAsync(Task<PaddockResult> write)
    {
        try
        {
            return await write;
        }
        catch (DbUpdateException exception) when (SqliteErrors.IsUniqueViolation(exception))
        {
            return new PaddockResult(PaddockOutcome.DuplicateName);
        }
    }
}
