using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Features.Dashboard;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Seeding;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>FR-001, through the real application and a SQLite file of its own.</summary>
public sealed class DashboardTests : IDisposable
{
    private static readonly DateTime Now = new(2030, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Uri Dashboard = new("/api/v1/dashboard", UriKind.Relative);
    private static readonly DashboardResponse Nothing =
        new(0, 0, 0, new ActiveAlertsByType(0, 0, 0), new DeviceHealth(0, 0, 0, 0, 0));

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PastureTrackDbContext Context()
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(_factory.DatabasePath);
        return new PastureTrackDbContext(options.Options);
    }

    private async Task<HttpClient> ClientAsync()
    {
        var client = _factory.CreateClient(); // starting the host creates the file
        await using var context = Context();
        await context.Database.MigrateAsync(Token);
        return client;
    }

    private static async Task<DashboardResponse> GetAsync(HttpClient client) =>
        Assert.IsType<DashboardResponse>(await client.GetFromJsonAsync<DashboardResponse>(Dashboard, Token));

    /// <summary>Adds a farm with the given animals and returns their keys and one collar's key.</summary>
    private async Task<(long[] Animals, long[] Collars)> FarmAsync(int active, int archived = 0, int collars = 0)
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);

        var animals = Enumerable.Range(1, active + archived)
            .Select(n => new Livestock(farm.Id, $"LV-{n:D4}", LivestockType.Cattle))
            .ToArray();
        foreach (var animal in animals.Skip(active))
        {
            animal.Archive(Now);
        }

        var devices = Enumerable.Range(1, collars).Select(n => new Device(farm.Id, $"COL-{n:D4}")).ToArray();
        context.AddRange(animals);
        context.AddRange(devices);
        await context.SaveChangesAsync(Token);
        return ([.. animals.Select(a => a.Id)], [.. devices.Select(d => d.Id)]);
    }

    private async Task AddAsync(params Alert[] alerts)
    {
        await using var context = Context();
        context.AddRange(alerts);
        await context.SaveChangesAsync(Token);
    }

    private static Alert Acknowledged(Alert alert)
    {
        alert.Acknowledge(Now);
        return alert;
    }

    private static Alert Resolved(Alert alert)
    {
        alert.Resolve(Now);
        return alert;
    }

    [Fact]
    public async Task AC001_4_AnEmptyDatabaseCountsZero()
    {
        var client = await ClientAsync();

        Assert.Equal(Nothing, await GetAsync(client));
    }

    [Fact]
    public async Task AC001_1_CountsOnlyAnimalsThatAreNotArchived()
    {
        var client = await ClientAsync();
        await FarmAsync(active: 3, archived: 2);

        Assert.Equal(3, (await GetAsync(client)).TotalLivestock);
    }

    [Fact]
    public async Task BR014_AcknowledgedAlertsStayActiveAndResolvedAlertsAreExcluded()
    {
        var client = await ClientAsync();
        var (animals, collars) = await FarmAsync(active: 3, collars: 4);
        await AddAsync(
            Alert.BoundaryBreach(animals[0], Now),
            Acknowledged(Alert.BoundaryBreach(animals[1], Now)),
            Resolved(Alert.BoundaryBreach(animals[2], Now)), // resolved, never acknowledged
            Alert.LowBattery(collars[0], Now),
            Alert.LowBattery(collars[1], Now),
            Resolved(Acknowledged(Alert.LowBattery(collars[2], Now))),
            Acknowledged(Alert.Offline(collars[3], Now)));

        var dashboard = await GetAsync(client);

        // The four collars have never reported and are not assigned.
        Assert.Equal(
            new DashboardResponse(3, 5, 3, new ActiveAlertsByType(2, 2, 1), new DeviceHealth(4, 0, 0, 0, 4)),
            dashboard);
    }

    [Fact]
    public async Task AC001_1_ATypeWithNoActiveAlertIsZero()
    {
        var client = await ClientAsync();
        var (_, collars) = await FarmAsync(active: 0, collars: 1);
        await AddAsync(Alert.Offline(collars[0], Now));

        Assert.Equal(new ActiveAlertsByType(0, 0, 1), (await GetAsync(client)).AlertsByType);
    }

    [Fact]
    public async Task AC001_2_TheSeededCountsMatchTheRecords()
    {
        var client = await ClientAsync();
        var runner = _factory.Services.GetRequiredService<SqliteTransactionRunner>();
        Assert.True(await new DemoDataSeeder(runner, new FixedTimeProvider(Now)).SeedAsync(Token));

        var dashboard = await GetAsync(client);

        await using var context = Context();
        var alerts = await context.Alerts.AsNoTracking().Where(a => a.ResolvedAt == null).ToListAsync(Token);
        Assert.Equal(await context.Livestock.CountAsync(a => a.ArchivedAt == null, Token), dashboard.TotalLivestock);
        Assert.Equal(alerts.Count, dashboard.ActiveAlerts);
        Assert.Equal(alerts.Count(a => a.AcknowledgedAt == null), dashboard.UnacknowledgedAlerts);
        Assert.Equal(
            new ActiveAlertsByType(
                alerts.Count(a => a.Type == AlertType.BoundaryBreach),
                alerts.Count(a => a.Type == AlertType.LowBattery),
                alerts.Count(a => a.Type == AlertType.Offline)),
            dashboard.AlertsByType);
    }

    [Fact]
    public async Task AC001_2_AWriteBetweenTheQueriesIsNotCounted()
    {
        var client = await ClientAsync();
        var (_, collars) = await FarmAsync(active: 1, collars: 1);
        var writer = new WriteAfterFirstQuery(() => AddAsync(Alert.Offline(collars[0], Now)));
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>().AddInterceptors(writer);
        options.UsePastureTrackSqlite(_factory.DatabasePath);
        await using var context = new PastureTrackDbContext(options.Options);

        var during = await new GetDashboardHandler(context, TimeProvider.System).HandleAsync(Token);

        Assert.True(writer.Wrote);
        Assert.Equal(0, during.ActiveAlerts);
        Assert.Equal(1, (await GetAsync(client)).ActiveAlerts);
    }

    [Fact]
    public async Task ReadingSucceedsWhileAnotherConnectionHoldsTheWriteLock()
    {
        var client = await ClientAsync();
        await FarmAsync(active: 2);
        await using var writer = Context();
        await using var transaction = await writer.Database.BeginTransactionAsync(Token); // BEGIN IMMEDIATE

        Assert.Equal(2, (await GetAsync(client)).TotalLivestock);
    }

    [Fact]
    public async Task ReadingChangesNothing()
    {
        var client = await ClientAsync();
        var (_, collars) = await FarmAsync(active: 2, collars: 1);
        await AddAsync(Alert.LowBattery(collars[0], Now));
        var before = await ContentsAsync();

        await GetAsync(client);

        Assert.Equal(before, await ContentsAsync());
    }

    private async Task<string> ContentsAsync()
    {
        await using var context = Context();
        return JsonSerializer.Serialize(new
        {
            Farms = await context.Farms.AsNoTracking().ToListAsync(Token),
            Livestock = await context.Livestock.AsNoTracking().ToListAsync(Token),
            Devices = await context.Devices.AsNoTracking().ToListAsync(Token),
            Alerts = await context.Alerts.AsNoTracking().ToListAsync(Token),
        });
    }

    [Fact]
    public async Task AC001_4_AFailedReadIsAProblemWithoutInternalDetail()
    {
        // Outside Development nothing is migrated, so there are no tables to read.
        await using var factory = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Dashboard, Token);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("SQLite", await response.Content.ReadAsStringAsync(Token), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheOpenApiDocumentDescribesTheDashboard()
    {
        var client = await ClientAsync();

        var document = await client.GetFromJsonAsync<JsonElement>(new Uri("/openapi/v1.json", UriKind.Relative), Token);

        var operation = document.GetProperty("paths").GetProperty("/api/v1/dashboard").GetProperty("get");
        Assert.Equal("GetDashboard", operation.GetProperty("operationId").GetString());
    }

    private sealed class WriteAfterFirstQuery(Func<Task> write) : DbCommandInterceptor
    {
        public bool Wrote { get; private set; }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (!Wrote)
            {
                Wrote = true;
                await write();
            }

            return result;
        }
    }
}
