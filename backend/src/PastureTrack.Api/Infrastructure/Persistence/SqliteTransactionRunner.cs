namespace PastureTrack.Api.Infrastructure.Persistence;

/// <summary>Raised when the write lock stayed busy through every attempt. Nothing was written.</summary>
public sealed class DatabaseBusyException(Exception inner)
    : Exception("The database is busy. Try again shortly.", inner);

/// <summary>
/// Runs one write as one transaction. EF Core's default serialisable transaction is
/// <c>BEGIN IMMEDIATE</c> on SQLite, so checks made inside cannot be invalidated before the write.
/// Only lock contention is retried, and always as a whole, with a new context.
/// </summary>
public sealed class SqliteTransactionRunner(IServiceScopeFactory scopes)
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
}
