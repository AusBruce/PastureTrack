using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Devices;

public enum RegisterDeviceOutcome
{
    Registered,
    DuplicateIdentifier,
    FarmMissing,
}

/// <param name="Outcome">What happened.</param>
/// <param name="Device">The new collar, when registered.</param>
/// <param name="ExistingId">The collar that holds the identifier, when it is a duplicate.</param>
public sealed record RegisterDeviceResult(
    RegisterDeviceOutcome Outcome, DeviceRecordResponse? Device = null, long? ExistingId = null);

/// <summary>
/// Adds one collar. Nothing else is written: it has no wearer, and its health stays unknown until
/// it first reports.
/// </summary>
public sealed class RegisterDeviceHandler(SqliteTransactionRunner transactions, PastureTrackDbContext reads)
{
    public async Task<RegisterDeviceResult> HandleAsync(NewDevice request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var device = await transactions.RunAsync(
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

                    var added = new Device(farmId.Value, request.Identifier, request.Label);
                    context.Devices.Add(added);
                    await context.SaveChangesAsync(token);
                    return DeviceRecordResponse.From(added);
                },
                cancellationToken);

            return device is null
                ? new RegisterDeviceResult(RegisterDeviceOutcome.FarmMissing)
                : new RegisterDeviceResult(RegisterDeviceOutcome.Registered, device);
        }
        // BR-002: the unique index is the only check, so there is no gap between asking and writing.
        catch (DbUpdateException exception) when (SqliteErrors.IsUniqueViolation(exception))
        {
            // Read only to say where it is: collars cannot be searched for, and are never deleted.
            var identifier = BusinessIdentifier.Parse(request.Identifier).Normalised;
            var existing = await reads.Devices
                .Where(d => d.NormalisedIdentifier == identifier)
                .Select(d => (long?)d.Id)
                .SingleOrDefaultAsync(cancellationToken);
            return new RegisterDeviceResult(RegisterDeviceOutcome.DuplicateIdentifier, ExistingId: existing);
        }
    }
}
