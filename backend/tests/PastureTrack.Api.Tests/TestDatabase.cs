using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Seeding;

namespace PastureTrack.Api.Tests;

/// <summary>A real SQLite file in its own temporary directory, removed afterwards.</summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("pasturetrack-").FullName;
    private readonly List<ServiceProvider> _providers = [];

    public string FilePath => Path.Combine(_directory, "test.db");

    public PastureTrackDbContext Context(int busyTimeoutSeconds = SqliteDatabase.BusyTimeoutSeconds)
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(FilePath, busyTimeoutSeconds);
        return new PastureTrackDbContext(options.Options);
    }

    public async Task<TestDatabase> MigrateAsync()
    {
        await using var context = Context();
        await context.Database.MigrateAsync();
        return this;
    }

    public SqliteTransactionRunner Runner(int busyTimeoutSeconds = SqliteDatabase.BusyTimeoutSeconds)
    {
        var provider = new ServiceCollection()
            .AddDbContext<PastureTrackDbContext>(o => o.UsePastureTrackSqlite(FilePath, busyTimeoutSeconds))
            .AddSingleton<SqliteTransactionRunner>()
            .BuildServiceProvider();
        _providers.Add(provider);
        return provider.GetRequiredService<SqliteTransactionRunner>();
    }

    public Task<bool> SeedAsync(DateTime now) =>
        new DemoDataSeeder(Runner(), new FixedTimeProvider(now)).SeedAsync();

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }

        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory)) // a web factory may dispose more than once
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

internal sealed class FixedTimeProvider(DateTime now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(now, TimeSpan.Zero);
}

/// <summary>The application pointed at a temporary database, never the developer's.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly TestDatabase _database = new();

    internal string DatabasePath => _database.FilePath;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Database:Path", _database.FilePath);
        // The timed check would change a test's data behind its back, and share its clock's timers.
        // Tests that are about the check run it themselves, or add it back.
        builder.ConfigureTestServices(services => services.Remove(services.Single(
            s => s.ServiceType == typeof(IHostedService) && s.ImplementationFactory is not null
                && s.ImplementationFactory.Method.ReturnType == typeof(AlertMonitor))));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _database.Dispose();
        }
    }
}

/// <summary>Lets the server do the first request, then loses the answer.</summary>
internal sealed class LoseFirstResponse : DelegatingHandler
{
    private bool _lost;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (_lost)
        {
            return response;
        }

        _lost = true;
        response.Dispose();
        throw new HttpRequestException("The connection was lost.");
    }
}
