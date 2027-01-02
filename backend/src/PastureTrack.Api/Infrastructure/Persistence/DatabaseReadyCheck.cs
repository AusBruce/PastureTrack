using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PastureTrack.Api.Infrastructure.Persistence;

/// <summary>
/// Ready to answer requests: the database is there and its schema is current. It reads only, and
/// does not create a missing file. The reason goes to the log, never into the response.
/// </summary>
public sealed class DatabaseReadyCheck(
    PastureTrackDbContext database, IConfiguration configuration, IHostEnvironment environment) : IHealthCheck
{
    public const string Tag = "ready";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var path = SqliteDatabase.DatabasePath(configuration, environment);
        if (!File.Exists(path))
        {
            return HealthCheckResult.Unhealthy($"There is no database at {path}.");
        }

        var pending = await database.Database.GetPendingMigrationsAsync(cancellationToken);
        return pending.Any()
            ? HealthCheckResult.Unhealthy("The database has migrations that have not been applied.")
            : HealthCheckResult.Healthy();
    }
}
