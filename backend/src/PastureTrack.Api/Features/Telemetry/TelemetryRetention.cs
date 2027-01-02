using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Telemetry;

/// <summary>
/// Removes readings older than the retention period, once at start and then on a timer, if a period is
/// configured. It runs in process in every application mode: no request can start or steer it.
/// <para>
/// The newest reading of every collar and of every animal stays, however old. An animal's last known
/// position is read from its readings, and must survive its collar being removed (Q13). Readings are the
/// only rows removed: they are never reattributed (BR-004), and assignments and alert episodes are
/// untouched. Nothing about live state changes, so the live revision does not move.
/// </para>
/// </summary>
public sealed partial class TelemetryRetention(
    SqliteTransactionRunner transactions,
    TimeProvider clock,
    IOptions<TelemetrySettings> settings,
    ILogger<TelemetryRetention> logger) : BackgroundService
{
    /// <summary>
    /// One batch: {0} is the cut-off and {1} the batch size. CROSS JOIN fixes the order SQLite reads
    /// in, so that each collar's expired readings are found by a seek on (DeviceId, RecordedAt) and
    /// the recent ones are never visited.
    /// </summary>
    public const string DeleteExpiredSql = """
        DELETE FROM "Telemetry" WHERE "Id" IN (
            SELECT t."Id" FROM "Devices" AS d CROSS JOIN "Telemetry" AS t
            WHERE t."DeviceId" = d."Id" AND t."RecordedAt" < {0}
              AND EXISTS (SELECT 1 FROM "Telemetry" AS n
                          WHERE n."DeviceId" = t."DeviceId" AND n."RecordedAt" > t."RecordedAt")
              AND (t."LivestockId" IS NULL
                   OR EXISTS (SELECT 1 FROM "Telemetry" AS a
                              WHERE a."LivestockId" = t."LivestockId" AND a."RecordedAt" > t."RecordedAt"))
            LIMIT {1})
        """;

    /// <summary>Lets a waiting writer take the lock between one batch and the next.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

    /// <summary>One pass, a batch at a time. Returns how many readings were removed.</summary>
    public async Task<int> CleanAsync(CancellationToken cancellationToken = default)
    {
        var options = settings.Value;
        if (!options.RetentionEnabled)
        {
            return 0;
        }

        // A reading exactly as old as the period is still kept.
        var cutoff = clock.GetUtcNow().UtcDateTime.AddHours(-options.RetentionHours);
        var removed = 0;
        while (true)
        {
            var batch = await transactions.RunAsync(
                (context, token) => context.Database.ExecuteSqlRawAsync(
                    DeleteExpiredSql, [cutoff, options.CleanupBatchSize], token),
                cancellationToken);
            removed += batch;
            if (batch < options.CleanupBatchSize)
            {
                break;
            }

            await Task.Delay(Pause, cancellationToken);
        }

        if (removed > 0)
        {
            Removed(removed, options.RetentionHours);
        }

        return removed;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Value.RetentionEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(
            TimeSpan.FromMinutes(settings.Value.CleanupIntervalMinutes), clock);
        try
        {
            do
            {
                try
                {
                    await CleanAsync(stoppingToken);
                }
#pragma warning disable CA1031 // Whatever went wrong, the next tick tries again.
                catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    CleanupFailed(exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    [LoggerMessage(LogLevel.Information, "Removed {Count} telemetry readings older than {Hours} hours.")]
    private partial void Removed(int count, int hours);

    [LoggerMessage(LogLevel.Error, "Removing expired telemetry failed. It is tried again at the next interval.")]
    private partial void CleanupFailed(Exception exception);
}

public static class TelemetryRetentionExtensions
{
    public static IServiceCollection AddTelemetryRetention(this IServiceCollection services)
    {
        services.AddOptions<TelemetrySettings>()
            .BindConfiguration(TelemetrySettings.Section)
            .Validate(
                settings => settings.IsValid(),
                "Telemetry settings are out of range: retention 0 to 8760 hours, cleanup interval 1 to 1440 "
                + "minutes, batch size 1 to 10000.")
            .ValidateOnStart();
        services.AddSingleton<TelemetryRetention>();
        services.AddHostedService(provider => provider.GetRequiredService<TelemetryRetention>());
        return services;
    }
}
