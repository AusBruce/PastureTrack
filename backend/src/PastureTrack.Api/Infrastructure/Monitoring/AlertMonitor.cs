using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Alerts;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Infrastructure.Monitoring;

/// <summary>
/// Looks at every collar once at start and then on a timer, in every application mode: the checks are
/// in process and no request can stop or steer them (AC-DA1.4). One pass is one write transaction, so
/// a reading cannot arrive between what it reads and what it writes, and passes never overlap.
/// </summary>
public sealed partial class AlertMonitor(
    SqliteTransactionRunner transactions,
    TimeProvider clock,
    IOptions<MonitoringSettings> settings,
    ILogger<AlertMonitor> logger) : BackgroundService
{
    /// <summary>One pass. Returns whether anything changed.</summary>
    public Task<bool> CheckAsync(CancellationToken cancellationToken = default) =>
        transactions.RunAsync(
            async (context, token) =>
            {
                // Read under the lock, like everything it is compared with.
                var now = clock.GetUtcNow().UtcDateTime;
                var farm = await context.Farms.OrderBy(f => f.Id).FirstOrDefaultAsync(token);
                return farm is not null && await DeviceEvaluation.EvaluateAsync(context, farm, now, token);
            },
            cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(settings.Value.OfflineCheckSeconds), clock);
        try
        {
            do
            {
                try
                {
                    await CheckAsync(stoppingToken);
                }
#pragma warning disable CA1031 // Whatever went wrong, the next tick tries again.
                catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    CheckFailed(exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    [LoggerMessage(LogLevel.Error, "Checking collars for alerts failed. It is tried again at the next interval.")]
    private partial void CheckFailed(Exception exception);
}
