using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PastureTrack.Api.Infrastructure.Persistence;

public static class SqliteDatabase
{
    /// <summary>How long a statement waits for the write lock before SQLite reports it as busy.</summary>
    public const int BusyTimeoutSeconds = 2;

    public static DbContextOptionsBuilder UsePastureTrackSqlite(
        this DbContextOptionsBuilder options, string path, int busyTimeoutSeconds = BusyTimeoutSeconds) =>
        options.AddInterceptors(SearchText.Registration.Instance).UseSqlite(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            DefaultTimeout = busyTimeoutSeconds, // zero would mean "wait for ever"
        }.ToString());

    public static IServiceCollection AddPersistence(this IServiceCollection services)
    {
        services.AddDbContext<PastureTrackDbContext>((provider, options) =>
        {
            var path = DatabasePath(
                provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<IHostEnvironment>());
            // SQLite creates the file but not its folder; this also serves `dotnet ef`.
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            options.UsePastureTrackSqlite(path);
        });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<SqliteTransactionRunner>();
        return services;
    }

    /// <summary>The database file. A relative path is relative to the application, not the shell.</summary>
    public static string DatabasePath(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["Database:Path"];
        return Path.GetFullPath(
            string.IsNullOrWhiteSpace(configured) ? "App_Data/pasturetrack.db" : configured,
            environment.ContentRootPath);
    }

    /// <summary>Applies pending migrations. Never deletes anything.</summary>
    public static async Task MigrateDatabaseAsync(this IHost host, CancellationToken cancellationToken = default)
    {
        using var scope = host.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PastureTrackDbContext>().Database;
        await database.MigrateAsync(cancellationToken);
    }
}

/// <summary>SQLite result codes, so that waiting for a lock is never mistaken for a broken rule.</summary>
public static class SqliteErrors
{
    private const int Busy = 5;
    private const int Locked = 6;
    private const int ForeignKey = 787;
    private const int PrimaryKey = 1555;
    private const int Unique = 2067;

    public static bool IsContention(Exception exception) =>
        Find(exception) is { SqliteErrorCode: Busy or Locked };

    public static bool IsUniqueViolation(Exception exception) =>
        Find(exception) is { SqliteExtendedErrorCode: Unique or PrimaryKey };

    public static bool IsForeignKeyViolation(Exception exception) =>
        Find(exception) is { SqliteExtendedErrorCode: ForeignKey };

    private static SqliteException? Find(Exception? exception) =>
        exception as SqliteException ?? (exception is null ? null : Find(exception.InnerException));
}
