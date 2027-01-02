using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Alerts;

/// <summary>Deliberately empty: a JSON body keeps another site from sending this as a plain form.</summary>
public sealed record AcknowledgeAlertRequest;

public enum AcknowledgeOutcome
{
    Done,
    NotFound,

    /// <summary>It resolved before anyone acknowledged it (Q19).</summary>
    Resolved,
}

/// <summary>
/// Records that someone has seen an alert, without resolving it (AC-013.3). The first time is kept,
/// and repeating the command writes nothing (AC-013.4).
/// </summary>
public sealed class AcknowledgeAlertHandler(SqliteTransactionRunner transactions, TimeProvider clock)
{
    public Task<(AcknowledgeOutcome Outcome, AlertResponse? Alert)> HandleAsync(
        long id, CancellationToken cancellationToken) =>
        transactions.RunAsync<(AcknowledgeOutcome, AlertResponse?)>(
            async (context, token) =>
            {
                var alert = await context.Alerts.SingleOrDefaultAsync(a => a.Id == id, token);
                if (alert is null)
                {
                    return (AcknowledgeOutcome.NotFound, null);
                }

                if (alert.AcknowledgedAt is null)
                {
                    if (alert.ResolvedAt is not null)
                    {
                        return (AcknowledgeOutcome.Resolved, null);
                    }

                    alert.Acknowledge(clock.GetUtcNow().UtcDateTime);
                    (await context.Farms.OrderBy(f => f.Id).FirstAsync(token)).NextLiveRevision();
                    await context.SaveChangesAsync(token);
                }

                var described = await context.DescribeAsync(context.Alerts.Where(a => a.Id == id), token);
                return (AcknowledgeOutcome.Done, described[0]);
            },
            cancellationToken);
}
