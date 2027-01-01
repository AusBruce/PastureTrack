using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Assignments;

/// <summary>
/// Puts a collar on an animal, in place of the one it wears if the caller asked for that. Every check
/// is made inside the write lock and before anything is written. Telemetry and alerts are untouched.
/// </summary>
public sealed class AssignCollarHandler(SqliteTransactionRunner transactions, TimeProvider clock)
{
    public async Task<AssignmentResult> HandleAsync(NewAssignment request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return await transactions.RunAsync(
                (context, token) => AssignAsync(context, request, token), cancellationToken);
        }
        // BR-003 and BR-004: the checks above hold the write lock, so this should not be reached.
        catch (DbUpdateException exception) when (SqliteErrors.IsUniqueViolation(exception))
        {
            return new AssignmentResult(AssignmentOutcome.Changed);
        }
    }

    private async Task<AssignmentResult> AssignAsync(
        PastureTrackDbContext context, NewAssignment request, CancellationToken token)
    {
        var animal = await context.Livestock.SingleOrDefaultAsync(a => a.Id == request.LivestockId, token);
        if (animal is null)
        {
            return new AssignmentResult(AssignmentOutcome.LivestockNotFound);
        }

        if (!await context.Devices.AnyAsync(d => d.Id == request.DeviceId && d.FarmId == animal.FarmId, token))
        {
            return new AssignmentResult(AssignmentOutcome.DeviceNotFound);
        }

        if (animal.ArchivedAt is not null)
        {
            return new AssignmentResult(AssignmentOutcome.Archived);
        }

        var worn = await context.DeviceAssignments
            .SingleOrDefaultAsync(a => a.LivestockId == animal.Id && a.EndedAt == null, token);
        if (request.ReplacedId is { } expected)
        {
            // The caller agreed to end one particular assignment, and no other.
            if (worn?.Id != expected)
            {
                return new AssignmentResult(AssignmentOutcome.Changed);
            }
        }
        else if (worn is not null)
        {
            return new AssignmentResult(AssignmentOutcome.AnimalAssigned);
        }

        var wearer = await (
            from assignment in context.DeviceAssignments
            where assignment.DeviceId == request.DeviceId && assignment.EndedAt == null
            join other in context.Livestock on assignment.LivestockId equals other.Id
            select new AssignmentWearer(other.Id, other.Identifier)).SingleOrDefaultAsync(token);
        if (wearer is not null)
        {
            return new AssignmentResult(AssignmentOutcome.DeviceAssigned, Wearer: wearer);
        }

        // Read under the lock, so that times are in the order the changes are made.
        var at = clock.GetUtcNow().UtcDateTime;

        // Periods must not overlap, which no index prevents: a clock that has stepped back is refused.
        if ((worn is not null && at <= worn.StartedAt)
            || await context.DeviceAssignments.AnyAsync(
                a => (a.DeviceId == request.DeviceId || a.LivestockId == animal.Id) && a.EndedAt > at, token))
        {
            return new AssignmentResult(AssignmentOutcome.TimeConflict);
        }

        if (worn is not null)
        {
            worn.End(at);
            // Saved first, so that the new row never meets the old one in the unique index.
            await context.SaveChangesAsync(token);
        }

        var added = new DeviceAssignment(request.DeviceId, animal.Id, at);
        context.DeviceAssignments.Add(added);
        var farm = await context.Farms.SingleAsync(f => f.Id == animal.FarmId, token);
        animal.RecordCollarChange(farm.NextLiveRevision());
        await context.SaveChangesAsync(token);
        return new AssignmentResult(AssignmentOutcome.Done, AssignmentResponse.From(added, worn));
    }
}
