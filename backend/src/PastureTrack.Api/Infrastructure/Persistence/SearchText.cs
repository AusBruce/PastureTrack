using System.Data.Common;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace PastureTrack.Api.Infrastructure.Persistence;

/// <summary>
/// Case folding for search and sorting. SQLite's own functions change the case of ASCII letters
/// only, so this one is registered on every connection.
/// </summary>
public static class SearchText
{
    public const string FunctionName = "pt_fold";

    /// <summary>Upper case, with accented letters composed, so that both ways of typing them match.</summary>
    public static string? Fold(string? text) => text?.Normalize(NormalizationForm.FormC).ToUpperInvariant();

    internal sealed class Registration : DbConnectionInterceptor
    {
        public static readonly Registration Instance = new();

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
            Register(connection);

        public override Task ConnectionOpenedAsync(
            DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Register(connection);
            return Task.CompletedTask;
        }

        private static void Register(DbConnection connection) =>
            ((SqliteConnection)connection).CreateFunction<string?, string?>(FunctionName, Fold, isDeterministic: true);
    }
}
