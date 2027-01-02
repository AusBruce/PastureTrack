using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Infrastructure.Seeding;

/// <summary><c>dotnet run -- seed</c>. A command, not an endpoint, and only in Development.</summary>
public static partial class SeedCommand
{
    public static async Task<int> RunAsync(IHost host, CancellationToken cancellationToken = default)
    {
        var logger = host.Services.GetRequiredService<ILogger<DemoDataSeeder>>();
        if (!host.Services.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            LogRefused(logger);
            return 1;
        }

        var timer = Stopwatch.StartNew();
        await host.MigrateDatabaseAsync(cancellationToken);
        var migration = timer.ElapsedMilliseconds;

        using var scope = host.Services.CreateScope();
        var seeder = ActivatorUtilities.CreateInstance<DemoDataSeeder>(scope.ServiceProvider);
        timer.Restart();
        var seeded = await seeder.SeedAsync(cancellationToken);
        var seeding = timer.ElapsedMilliseconds;

        var database = scope.ServiceProvider.GetRequiredService<PastureTrackDbContext>();
        var path = database.Database.GetDbConnection().DataSource;
        if (!seeded)
        {
            LogSkipped(logger, path);
            return 0;
        }

        LogSeeded(logger, path, migration, seeding,
            await database.Livestock.CountAsync(cancellationToken),
            await database.Devices.CountAsync(cancellationToken),
            await database.Telemetry.CountAsync(cancellationToken),
            await database.Alerts.CountAsync(cancellationToken));
        return 0;
    }

    /// <summary>For a demonstration deployment: seeds a database that holds nothing, and no other.</summary>
    public static async Task SeedIfEmptyAsync(this IHost host, CancellationToken cancellationToken = default)
    {
        using var scope = host.Services.CreateScope();
        var seeder = ActivatorUtilities.CreateInstance<DemoDataSeeder>(scope.ServiceProvider);
        if (await seeder.SeedAsync(cancellationToken))
        {
            LogInitialised(scope.ServiceProvider.GetRequiredService<ILogger<DemoDataSeeder>>());
        }
    }

    [LoggerMessage(LogLevel.Information, "The database was empty and now holds the simulated demonstration farm.")]
    private static partial void LogInitialised(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Seeding is allowed only in the Development environment.")]
    private static partial void LogRefused(ILogger logger);

    [LoggerMessage(LogLevel.Warning, "Nothing was changed: {DatabasePath} already holds data.")]
    private static partial void LogSkipped(ILogger logger, string databasePath);

    [LoggerMessage(LogLevel.Information,
        "Seeded {DatabasePath} (migration {MigrationMs} ms, seeding {SeedMs} ms): {Livestock} livestock, "
        + "{Devices} devices, {Telemetry} telemetry readings, {Alerts} alerts.")]
    private static partial void LogSeeded(ILogger logger, string databasePath, long migrationMs, long seedMs,
        int livestock, int devices, int telemetry, int alerts);
}
