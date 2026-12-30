using System.Data.Common;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Features.Dashboard;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Seeding;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>FR-002, through the real application, a SQLite file and a clock the test controls.</summary>
public sealed class DeviceHealthTests : IDisposable
{
    private static readonly DateTime Now = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory = new();
    private readonly AdjustableClock _clock = new() { Now = Now };
    private readonly List<IDisposable> _hosts = [];
    private long _farmId;
    private int _collars;

    public void Dispose()
    {
        _hosts.ForEach(host => host.Dispose());
        _factory.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PastureTrackDbContext Context(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>().AddInterceptors(interceptors);
        options.UsePastureTrackSqlite(_factory.DatabasePath);
        return new PastureTrackDbContext(options.Options);
    }

    private async Task<HttpClient> ClientAsync()
    {
        var host = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_clock)));
        _hosts.Add(host);
        var client = host.CreateClient();
        await using var context = Context();
        await context.Database.MigrateAsync(Token);
        return client;
    }

    private static async Task<DeviceHealth> GetAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<DashboardResponse>(
            new Uri("/api/v1/dashboard", UriKind.Relative), Token);
        return Assert.IsType<DashboardResponse>(response).DeviceHealth;
    }

    private async Task<HttpClient> FarmAsync()
    {
        var client = await ClientAsync();
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);
        _farmId = farm.Id;
        return client;
    }

    /// <summary>Adds a collar, with one reading unless <paramref name="silentFor"/> is null.</summary>
    private async Task<long> CollarAsync(
        TimeSpan? silentFor = null, double battery = 80, TimeSpan? recordedBeforeReceipt = null)
    {
        await using var context = Context();
        var collar = new Device(_farmId, $"COL-{++_collars:D4}");
        context.Add(collar);
        await context.SaveChangesAsync(Token);
        if (silentFor is { } silence)
        {
            var received = Now - silence;
            collar.RecordReading(new Telemetry(
                collar.Id, null, new GeoCoordinate(-37, 145), battery,
                received - (recordedBeforeReceipt ?? TimeSpan.Zero), received));
            await context.SaveChangesAsync(Token);
        }

        return collar.Id;
    }

    private async Task AssignAsync(long collarId, DateTime startedAt, DateTime? endedAt = null)
    {
        await using var context = Context();
        var animal = new Livestock(_farmId, $"LV-{collarId:D4}-{startedAt.Ticks}", LivestockType.Sheep);
        context.Add(animal);
        await context.SaveChangesAsync(Token);
        var assignment = new DeviceAssignment(collarId, animal.Id, startedAt);
        if (endedAt is { } end)
        {
            assignment.End(end);
        }

        context.Add(assignment);
        await context.SaveChangesAsync(Token);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(19, 1)]
    [InlineData(19.9, 1)]
    [InlineData(20, 0)]
    [InlineData(21, 0)]
    [InlineData(100, 0)]
    public async Task BR006_LowBatteryIsBelowTheThresholdOnly(double battery, int low)
    {
        var client = await FarmAsync();
        await CollarAsync(TimeSpan.Zero, battery);

        Assert.Equal(low, (await GetAsync(client)).LowBattery);
    }

    [Theory]
    [InlineData((14 * 60) + 59, true)]
    [InlineData(15 * 60, true)]
    [InlineData((15 * 60) + 1, false)]
    [InlineData(6 * 60 * 60, false)]
    public async Task BR007_OfflineIsMoreThanTheThresholdOfSilence(int silentSeconds, bool online)
    {
        var client = await FarmAsync();
        await CollarAsync(TimeSpan.FromSeconds(silentSeconds));

        var health = await GetAsync(client);

        Assert.Equal(new DeviceHealth(1, online ? 1 : 0, online ? 0 : 1, 0, 0), health);
    }

    [Fact]
    public async Task BR007_ADelayedReadingIsMeasuredFromReceiptNotRecording()
    {
        var client = await FarmAsync();
        await CollarAsync(TimeSpan.FromMinutes(1), recordedBeforeReceipt: TimeSpan.FromHours(5));

        Assert.Equal(1, (await GetAsync(client)).Online);
    }

    [Fact]
    public async Task TheFarmsOwnThresholdsApply()
    {
        var client = await FarmAsync();
        await using (var context = Context())
        {
            await context.Farms.ExecuteUpdateAsync(
                farm => farm.SetProperty(f => f.LowBatteryPercent, 50).SetProperty(f => f.OfflineMinutes, 60), Token);
        }

        await CollarAsync(TimeSpan.FromMinutes(60), battery: 49);
        await CollarAsync(TimeSpan.FromMinutes(61), battery: 50);

        Assert.Equal(new DeviceHealth(2, 1, 1, 1, 0), await GetAsync(client));
    }

    [Fact]
    public async Task AC002_4_OfflineAndLowBatteryAreCountedIndependently()
    {
        var client = await FarmAsync();
        await CollarAsync(TimeSpan.Zero, battery: 5);
        await CollarAsync(TimeSpan.FromHours(1), battery: 5);
        await CollarAsync(TimeSpan.FromHours(1), battery: 90);

        Assert.Equal(new DeviceHealth(3, 1, 2, 2, 0), await GetAsync(client));
    }

    [Fact]
    public async Task ACollarThatNeverReportedAndIsUnassignedAwaitsItsFirstSignal()
    {
        var client = await FarmAsync();
        await CollarAsync();
        _clock.Now = Now.AddYears(1);

        Assert.Equal(new DeviceHealth(1, 0, 0, 0, 1), await GetAsync(client));
    }

    [Theory]
    [InlineData((14 * 60) + 59, false)]
    [InlineData(15 * 60, false)]
    [InlineData((15 * 60) + 1, true)]
    public async Task A7_AnAssignedCollarThatNeverReportedIsMeasuredFromItsAssignment(int assignedSeconds, bool offline)
    {
        var client = await FarmAsync();
        await AssignAsync(await CollarAsync(), Now.AddSeconds(-assignedSeconds));

        var health = await GetAsync(client);

        Assert.Equal(new DeviceHealth(1, 0, offline ? 1 : 0, 0, offline ? 0 : 1), health);
    }

    [Fact]
    public async Task EndedAssignmentsNeitherCountACollarTwiceNorStartItsClock()
    {
        var client = await FarmAsync();
        var reporting = await CollarAsync(TimeSpan.Zero);
        var silent = await CollarAsync();
        foreach (var collar in new[] { reporting, silent })
        {
            await AssignAsync(collar, Now.AddDays(-9), Now.AddDays(-8));
            await AssignAsync(collar, Now.AddDays(-7), Now.AddDays(-6));
        }

        await AssignAsync(reporting, Now.AddDays(-1));

        Assert.Equal(new DeviceHealth(2, 1, 0, 0, 1), await GetAsync(client));
    }

    [Fact]
    public async Task AdvancingTheClockTakesCollarsOfflineWithoutNewData()
    {
        var client = await FarmAsync();
        await CollarAsync(TimeSpan.Zero, battery: 10);
        await AssignAsync(await CollarAsync(), Now);
        Assert.Equal(new DeviceHealth(2, 1, 0, 1, 1), await GetAsync(client));

        _clock.Now = Now.AddMinutes(15).AddSeconds(1);

        Assert.Equal(new DeviceHealth(2, 0, 2, 1, 0), await GetAsync(client));
    }

    [Fact]
    public async Task TheSeededCountsAtSeedingTimeMatchTheDomainRules()
    {
        var client = await ClientAsync();
        var runner = _factory.Services.GetRequiredService<SqliteTransactionRunner>();
        Assert.True(await new DemoDataSeeder(runner, _clock).SeedAsync(Token));

        var health = await GetAsync(client);

        Assert.Equal(new DeviceHealth(510, 470, 35, 30, 5), health);
        await using var context = Context();
        var farm = await context.Farms.SingleAsync(Token);
        var collars = await context.Devices.AsNoTracking().ToListAsync(Token);
        Assert.Equal(health.Offline, collars.Count(c =>
            c.LastReceivedAt is { } at && ConnectivityPolicy.IsOffline(at, Now, farm.OfflineMinutes)));
        Assert.Equal(health.LowBattery, collars.Count(c =>
            c.LastBatteryPercent is { } level && BatteryPolicy.IsLow(level, farm.LowBatteryPercent)));
    }

    [Fact]
    public async Task AWriteBetweenTheQueriesIsNotCounted()
    {
        var client = await FarmAsync();
        var writer = new WriteAfterFirstQuery(() => CollarAsync(TimeSpan.Zero));
        await using var context = Context(writer);

        var during = await new GetDashboardHandler(context, _clock).HandleAsync(Token);

        Assert.Equal(0, during.DeviceHealth.TotalDevices);
        Assert.Equal(1, (await GetAsync(client)).TotalDevices);
    }

    private sealed class AdjustableClock : TimeProvider
    {
        public DateTime Now { get; set; }

        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class WriteAfterFirstQuery(Func<Task> write) : DbCommandInterceptor
    {
        private bool _wrote;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (!_wrote)
            {
                _wrote = true;
                await write();
            }

            return result;
        }
    }
}
