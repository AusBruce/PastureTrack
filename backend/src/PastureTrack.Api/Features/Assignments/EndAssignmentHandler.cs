using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Assignments;

/// <summary>Takes a collar off. The row stays, with the time it ended (AC-022.4).</summary>
public sealed class EndAssignmentHandler(SqliteTransactionRunner transactions, TimeProvider clock)
{
    public Task<AssignmentResult> HandleAsync(long id, CancellationToken cancellationToken) =>
        transactions.RunAsync(
            async (context, token) =>
            {
                var assignment = await context.DeviceAssignments.SingleOrDefaultAsync(a => a.Id == id, token);
                if (assignment is null)
                {
                    return new AssignmentResult(AssignmentOutcome.AssignmentNotFound);
                }

                if (assignment.EndedAt is not null)
                {
                    return new AssignmentResult(AssignmentOutcome.Ended);
                }

                var at = clock.GetUtcNow().UtcDateTime;
                if (at <= assignment.StartedAt)
                {
                    return new AssignmentResult(AssignmentOutcome.TimeConflict);
                }

                assignment.End(at);
                var animal = await context.Livestock.SingleAsync(a => a.Id == assignment.LivestockId, token);
                var farm = await context.Farms.SingleAsync(f => f.Id == animal.FarmId, token);
                animal.RecordCollarChange(farm.NextLiveRevision());
                await context.SaveChangesAsync(token);
                return new AssignmentResult(AssignmentOutcome.Done, AssignmentResponse.From(assignment));
            },
            cancellationToken);
}
