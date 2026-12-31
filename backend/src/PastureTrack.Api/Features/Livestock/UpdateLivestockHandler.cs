using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Livestock;

public enum UpdateOutcome
{
    Updated,
    NotFound,
    Archived,
    VersionConflict,
}

/// <summary>Changes the name and type of one animal, if the caller has seen its latest version.</summary>
public sealed class UpdateLivestockHandler(SqliteTransactionRunner transactions)
{
    public Task<(UpdateOutcome Outcome, LivestockRecordResponse? Animal)> HandleAsync(
        long id, LivestockChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        // The write lock is held from here to the commit, so the version cannot move after the check.
        return transactions.RunAsync<(UpdateOutcome, LivestockRecordResponse?)>(
            async (context, token) =>
            {
                var animal = await context.Livestock.SingleOrDefaultAsync(a => a.Id == id, token);
                if (animal is null)
                {
                    return (UpdateOutcome.NotFound, null);
                }

                if (animal.ArchivedAt is not null)
                {
                    return (UpdateOutcome.Archived, null);
                }

                // Checked even when nothing would change: the caller has not seen the current record.
                if (animal.Version != change.Version)
                {
                    return (UpdateOutcome.VersionConflict, null);
                }

                if (animal.Update(change.Name, change.Type))
                {
                    await context.SaveChangesAsync(token);
                }

                return (UpdateOutcome.Updated, LivestockRecordResponse.From(animal));
            },
            cancellationToken);
    }
}
