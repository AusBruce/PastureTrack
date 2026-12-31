using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Livestock;

public enum RegisterOutcome
{
    Registered,
    DuplicateIdentifier,
    FarmMissing,
}

/// <summary>Adds one animal. Nothing else is written: it has no collar, paddock or location yet.</summary>
public sealed class RegisterLivestockHandler(SqliteTransactionRunner transactions)
{
    public async Task<(RegisterOutcome Outcome, LivestockRecordResponse? Animal)> HandleAsync(
        NewLivestock request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var animal = await transactions.RunAsync(
                async (context, token) =>
                {
                    var farmId = await context.Farms
                        .OrderBy(f => f.Id)
                        .Select(f => (long?)f.Id)
                        .FirstOrDefaultAsync(token);
                    if (farmId is null)
                    {
                        return null;
                    }

                    var added = new Domain.Livestock(farmId.Value, request.Identifier, request.Type, request.Name);
                    context.Livestock.Add(added);
                    await context.SaveChangesAsync(token);
                    return LivestockRecordResponse.From(added);
                },
                cancellationToken);

            return animal is null ? (RegisterOutcome.FarmMissing, null) : (RegisterOutcome.Registered, animal);
        }
        // BR-001: the unique index is the only check, so there is no gap between asking and writing.
        catch (DbUpdateException exception) when (SqliteErrors.IsUniqueViolation(exception))
        {
            return (RegisterOutcome.DuplicateIdentifier, null);
        }
    }
}
