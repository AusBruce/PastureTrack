using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Devices;

public enum UpdateDeviceOutcome
{
    Updated,
    NotFound,
    VersionConflict,
}

/// <summary>Changes the label of one collar, if the caller has seen its latest version.</summary>
public sealed class UpdateDeviceHandler(SqliteTransactionRunner transactions)
{
    public Task<(UpdateDeviceOutcome Outcome, DeviceRecordResponse? Device)> HandleAsync(
        long id, DeviceChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        // The write lock is held from here to the commit, so neither the version nor a reading can
        // move after the row is loaded. Only the label and version columns are then written.
        return transactions.RunAsync<(UpdateDeviceOutcome, DeviceRecordResponse?)>(
            async (context, token) =>
            {
                var device = await context.Devices.SingleOrDefaultAsync(d => d.Id == id, token);
                if (device is null)
                {
                    return (UpdateDeviceOutcome.NotFound, null);
                }

                // Checked even when nothing would change: the caller has not seen the current record.
                if (device.Version != change.Version)
                {
                    return (UpdateDeviceOutcome.VersionConflict, null);
                }

                if (device.UpdateLabel(change.Label))
                {
                    await context.SaveChangesAsync(token);
                }

                return (UpdateDeviceOutcome.Updated, DeviceRecordResponse.From(device));
            },
            cancellationToken);
    }
}
