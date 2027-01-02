using PastureTrack.Api.Infrastructure.Live;

namespace PastureTrack.Api.Infrastructure.Persistence;

/// <summary>Raised when the write lock stayed busy through every attempt. Nothing was written.</summary>
public sealed class DatabaseBusyException(Exception inner)
    : Exception("The database is busy. Try again shortly.", inner);

/// <summary>
/// Runs one write as one transaction. EF Core's default serialisable transaction is
/// <c>BEGIN IMMEDIATE</c> on SQLite, so checks made inside cannot be invalidated before the write.
/// Only lock contention is retried, and always as a whole, with a new context. What the transaction
/// changed is announced only once it has committed.
/// </summary>
public sealed partial class SqliteTransactionRunner(
    IServiceScopeFactory scopes,
    ILiveNotifier? notifier = null,
    ILogger<SqliteTransactionRunner>? logger = null)
{
    public const int MaxAttempts = 3;

    public async Task<T> RunAsync<T>(
        Func<PastureTrackDbContext, CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<PastureTrackDbContext>();
                await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                var result = await work(context, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                Announce(context.Changes);
                return result;
            }
            catch (Exception exception) when (SqliteErrors.IsContention(exception))
            {
                if (attempt >= MaxAttempts)
                {
                    throw new DatabaseBusyException(exception);
                }

                // Backoff with jitter, so that competing writers do not retry in step.
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt + Random.Shared.Next(100)), cancellationToken);
            }
        }
    }

    // The change is committed: nothing here may fail the caller, least of all into a retry.
    private void Announce(LiveChanges changes)
    {
        if (notifier is null || !changes.Any)
        {
            return;
        }

        try
        {
            notifier.Publish(changes);
        }
#pragma warning disable CA1031 // Any failure here is only a missed hint.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            if (logger is not null)
            {
                AnnouncementFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(LogLevel.Warning, "A committed change could not be announced. Clients catch up when they next read.")]
    private static partial void AnnouncementFailed(ILogger logger, Exception exception);
}
