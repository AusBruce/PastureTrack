using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace PastureTrack.Api.Infrastructure.Persistence;

public static class ReadSnapshot
{
    /// <summary>
    /// Starts a deferred transaction, so that several queries see the same data without taking the
    /// write lock, unlike EF Core's default <c>BEGIN IMMEDIATE</c>. For reads only. Disposing the
    /// context ends it.
    /// </summary>
    public static async Task<IDbContextTransaction> BeginReadSnapshotAsync(
        this PastureTrackDbContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        await context.Database.OpenConnectionAsync(cancellationToken);
        var connection = (SqliteConnection)context.Database.GetDbConnection();
        var transaction = connection.BeginTransaction(deferred: true);
        return await context.Database.UseTransactionAsync(transaction, cancellationToken)
            ?? throw new InvalidOperationException("The read transaction was not accepted.");
    }
}
