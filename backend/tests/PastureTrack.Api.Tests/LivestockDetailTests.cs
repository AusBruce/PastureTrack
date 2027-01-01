using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// AC-005.2 to AC-005.4. Each test has its own database, holding a farm and two paddocks, and a
/// clock fixed at <see cref="LivestockApiFixture.Now"/>.
/// </summary>
public sealed class LivestockDetailTests : LivestockApiFixture
{
    private static readonly TimeSpan Threshold = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private long _farm;
    private Paddock _north = null!;
    private Paddock _south = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // These are about silence, ownership and the stored stale mark, over hours. Freshness by age has
    // its own tests (FreshnessTests), so the window is held wide open here.
    protected override void Configure(IWebHostBuilder builder) =>
        builder.UseSetting("Monitoring:LocationFreshnessMinutes", "1440");

    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Perth", "test");
        context.Add(farm);
        await context.SaveChangesAsync();
        _farm = farm.Id;

        GeoCoordinate[] square = [new(-37, 145), new(-37, 145.01), new(-37.01, 145.01), new(-37.01, 145)];
        _north = new Paddock(_farm, "North", square);
        _south = new Paddock(_farm, "South", square);
        context.AddRange(_north, _south);
        await context.SaveChangesAsync();
    }

    private async Task<T> AddAsync<T>(T entity)
        where T : class
    {
        await using var context = Context();
        context.Add(entity);
        await context.SaveChangesAsync(Token);
        return entity;
    }

    private Task<Domain.Livestock> AnimalAsync(string identifier = "LV-1", string? name = null) =>
        AddAsync(new Domain.Livestock(_farm, identifier, LivestockType.Cattle, name));

    private Task<Device> CollarAsync(string identifier = "COL-1") => AddAsync(new Device(_farm, identifier));

    private Task<DeviceAssignment> WearAsync(Device collar, Domain.Livestock animal, TimeSpan startedAgo, TimeSpan? endedAgo = null)
    {
        var assignment = new DeviceAssignment(collar.Id, animal.Id, Now - startedAgo);
        if (endedAgo is { } ago)
        {
            assignment.End(Now - ago);
        }

        return AddAsync(assignment);
    }

    /// <summary>Stores a reading as ingestion would: attributed, and recorded on the collar.</summary>
    private async Task ReportAsync(Device collar, Domain.Livestock? wearer, TimeSpan recordedAgo,
        TimeSpan? receivedAgo = null, double latitude = -37.005, double battery = 80)
    {
        await using var context = Context();
        var device = await context.Devices.SingleAsync(d => d.Id == collar.Id, Token);
        var reading = new Telemetry(collar.Id, wearer?.Id, new GeoCoordinate(latitude, 145.005), battery,
            Now - recordedAgo, Now - (receivedAgo ?? recordedAgo));
        device.RecordReading(reading);
        context.Add(reading);
        await context.SaveChangesAsync(Token);
    }

    private async Task<LivestockDetailResponse> GetAsync(Domain.Livestock animal) =>
        Assert.IsType<LivestockDetailResponse>(await Client.GetFromJsonAsync<LivestockDetailResponse>(
            Address(animal.Id), Token));

    private static Uri Address(object id) => new($"/api/v1/livestock/{id}", UriKind.Relative);

    [Fact]
    public async Task AC005_2_ReturnsTheRecordCurrentAssignmentsLocationAndActiveAlerts()
    {
        var animal = await AnimalAsync("LV-0001", "Willow 1");
        var collar = await CollarAsync("COL-1001");
        var worn = await WearAsync(collar, animal, TimeSpan.FromDays(1));
        var placed = await AddAsync(new PaddockAssignment(_north.Id, animal.Id, Now.AddDays(-1)));
        await ReportAsync(collar, animal, TimeSpan.FromMinutes(1), battery: 78);
        var alert = await AddAsync(Alert.BoundaryBreach(animal.Id, Now.AddMinutes(-5)));

        var detail = await GetAsync(animal);

        Assert.Equal(
            (animal.Id, "LV-0001", "Willow 1", "Cattle", (DateTime?)null, "Australia/Perth"),
            (detail.Id, detail.Identifier, detail.Name, detail.Type, detail.ArchivedAt, detail.TimeZone));
        Assert.Equal(new LivestockPaddock(_north.Id, "North", placed.Id), detail.Paddock);
        Assert.Equal(
            new LivestockCollar(collar.Id, "COL-1001", CollarStatus.Online, 78, Now.AddMinutes(-1), worn.Id, null),
            detail.Collar);
        Assert.Equal(new LivestockLocation(-37.005, 145.005, Now.AddMinutes(-1), IsStale: false), detail.LastLocation);
        Assert.Equal([new LivestockAlert(alert.Id, "BoundaryBreach", Now.AddMinutes(-5), null)], detail.ActiveAlerts);
    }

    [Fact]
    public async Task AC005_3_MissingValuesAreNullAndNoAlertsIsEmpty()
    {
        var detail = await GetAsync(await AnimalAsync());

        Assert.Null(detail.Name);
        Assert.Null(detail.Paddock);
        Assert.Null(detail.Collar);
        Assert.Null(detail.LastLocation);
        Assert.Empty(detail.ActiveAlerts);
    }

    [Fact]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-005")]
    public async Task EndedAssignmentsAreNeitherTheCurrentCollarNorTheCurrentPaddock()
    {
        var animal = await AnimalAsync();
        var old = await CollarAsync("COL-OLD");
        await WearAsync(old, animal, TimeSpan.FromDays(3), endedAgo: TimeSpan.FromDays(2));
        var left = new PaddockAssignment(_south.Id, animal.Id, Now.AddDays(-3));
        left.End(Now.AddDays(-2));
        await AddAsync(left);

        var without = await GetAsync(animal);
        Assert.Null(without.Collar);
        Assert.Null(without.Paddock);

        var current = await CollarAsync("COL-NEW");
        await WearAsync(current, animal, TimeSpan.FromDays(1));
        await AddAsync(new PaddockAssignment(_north.Id, animal.Id, Now.AddDays(-1)));

        var detail = await GetAsync(animal);
        Assert.Equal("COL-NEW", detail.Collar?.Identifier);
        Assert.Equal("North", detail.Paddock?.Name);
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task AReassignedCollarShowsEachAnimalOnlyItsOwnReadings()
    {
        var first = await AnimalAsync("LV-1");
        var second = await AnimalAsync("LV-2");
        var collar = await CollarAsync();
        await WearAsync(collar, first, TimeSpan.FromDays(1), endedAgo: TimeSpan.FromMinutes(30));
        await WearAsync(collar, second, TimeSpan.FromMinutes(30));
        await ReportAsync(collar, first, TimeSpan.FromMinutes(40), latitude: -37.001);

        // The collar's own last position is the first animal's, and must not reach the second.
        Assert.Null((await GetAsync(second)).LastLocation);
        Assert.Equal(-37.001, (await GetAsync(first)).LastLocation?.Latitude);

        await ReportAsync(collar, second, TimeSpan.FromMinutes(1), latitude: -37.002);

        Assert.Equal(-37.002, (await GetAsync(second)).LastLocation?.Latitude);
        var before = await GetAsync(first);
        Assert.Equal(new LivestockLocation(-37.001, 145.005, Now.AddMinutes(-40), IsStale: true), before.LastLocation);
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task ADelayedUploadFromAnEarlierWearerDoesNotReachTheNewOne()
    {
        var first = await AnimalAsync("LV-1");
        var second = await AnimalAsync("LV-2");
        var collar = await CollarAsync();
        await WearAsync(collar, first, TimeSpan.FromDays(1), endedAgo: TimeSpan.FromMinutes(30));
        await WearAsync(collar, second, TimeSpan.FromMinutes(30));
        await ReportAsync(collar, first, TimeSpan.FromMinutes(31), receivedAgo: TimeSpan.Zero);

        var detail = await GetAsync(second);

        Assert.Null(detail.LastLocation);
        Assert.Equal(CollarStatus.Online, detail.Collar?.Status); // the collar is communicating (BR-007)
    }

    [Fact]
    public async Task TheLatestReadingIsTheLatestRecordedNotTheLatestReceived()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.FromMinutes(5), latitude: -37.001);
        await ReportAsync(collar, animal, TimeSpan.FromHours(2), receivedAgo: TimeSpan.Zero, latitude: -37.009);

        var detail = await GetAsync(animal);

        Assert.Equal(-37.001, detail.LastLocation?.Latitude);
        Assert.Equal(Now, detail.Collar?.LastReceivedAt);
    }

    [Fact]
    public async Task ReadingsRecordedAtTheSameTimeAreSettledByReceiptThenByStorageOrder()
    {
        var animal = await AnimalAsync();
        var first = await CollarAsync("COL-1");
        var second = await CollarAsync("COL-2");
        var third = await CollarAsync("COL-3");
        var recorded = TimeSpan.FromMinutes(10);
        await ReportAsync(first, animal, recorded, receivedAgo: TimeSpan.FromMinutes(1), latitude: -37.001);
        await ReportAsync(second, animal, recorded, receivedAgo: TimeSpan.FromMinutes(2), latitude: -37.002);

        Assert.Equal(-37.001, (await GetAsync(animal)).LastLocation?.Latitude);

        await ReportAsync(third, animal, recorded, receivedAgo: TimeSpan.FromMinutes(1), latitude: -37.003);

        Assert.Equal(-37.003, (await GetAsync(animal)).LastLocation?.Latitude);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task AnOldCollarsReadingIsStaleEvenWhileTheNewCollarIsOnline()
    {
        var animal = await AnimalAsync();
        var old = await CollarAsync("COL-OLD");
        var current = await CollarAsync("COL-NEW");
        await WearAsync(old, animal, TimeSpan.FromDays(1), endedAgo: TimeSpan.FromHours(1));
        await WearAsync(current, animal, TimeSpan.FromHours(1));
        await ReportAsync(old, animal, TimeSpan.FromHours(2));
        await ReportAsync(current, null, TimeSpan.Zero); // heard from, with nothing about this animal

        var detail = await GetAsync(animal);

        Assert.Equal(CollarStatus.Online, detail.Collar?.Status);
        Assert.True(detail.LastLocation?.IsStale);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task AReadingFromAnEarlierPeriodOfTheSameCollarIsStale()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(2), endedAgo: TimeSpan.FromDays(1));
        await WearAsync(collar, animal, TimeSpan.FromHours(1));
        await ReportAsync(collar, animal, TimeSpan.FromHours(30), receivedAgo: TimeSpan.Zero);

        Assert.True((await GetAsync(animal)).LastLocation?.IsStale);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task TheStoredStaleMarkIsHonoured()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.Zero);
        await using (var context = Context())
        {
            var stored = await context.Livestock.SingleAsync(l => l.Id == animal.Id, Token);
            stored.ApplyLocation(new GeoCoordinate(-37.005, 145.005), Now, 1);
            stored.MarkLocationStale(2);
            await context.SaveChangesAsync(Token);
        }

        var detail = await GetAsync(animal);

        Assert.Equal(CollarStatus.Online, detail.Collar?.Status);
        Assert.True(detail.LastLocation?.IsStale);
    }

    [Theory]
    [InlineData(0, CollarStatus.Online, false)]
    [InlineData(15 * 60, CollarStatus.Online, false)]
    [InlineData((15 * 60) + 1, CollarStatus.Offline, true)]
    [Trait("Rule", "BR-007")]
    [Trait("Rule", "BR-013")]
    public async Task OfflineIsMoreThanTheThresholdAndMakesTheLocationStale(
        int silentSeconds, CollarStatus status, bool stale)
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.FromSeconds(silentSeconds));

        var detail = await GetAsync(animal);

        Assert.Equal(status, detail.Collar?.Status);
        Assert.Equal(stale, detail.LastLocation?.IsStale);
    }

    [Theory]
    [InlineData(false, CollarStatus.AwaitingFirstSignal)]
    [InlineData(true, CollarStatus.Offline)]
    [Trait("Rule", "BR-007")]
    public async Task ACollarThatNeverReportedIsMeasuredFromItsAssignment(bool overdue, CollarStatus status)
    {
        var animal = await AnimalAsync();
        await WearAsync(await CollarAsync(), animal, overdue ? Threshold + Second : Threshold);

        var collar = (await GetAsync(animal)).Collar;

        Assert.Equal(status, collar?.Status);
        Assert.Null(collar?.BatteryPercent);
        Assert.Null(collar?.LastReceivedAt);
    }

    [Fact]
    [Trait("Rule", "BR-007")]
    public async Task TheFarmsOwnOfflineThresholdApplies()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.FromMinutes(30));
        await using (var context = Context())
        {
            await context.Database.ExecuteSqlAsync($"UPDATE Farms SET OfflineMinutes = 30", Token);
        }

        Assert.Equal(CollarStatus.Online, (await GetAsync(animal)).Collar?.Status);
    }

    [Fact]
    public async Task ABatteryReadingOfZeroIsAReadingNotAMissingValue()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.Zero, battery: 0);

        var body = await Client.GetStringAsync(Address(animal.Id), Token);

        Assert.Contains("\"batteryPercent\":0,", body, StringComparison.Ordinal);
        Assert.Contains("\"recordedAt\":\"2030-03-01T12:00:00Z\"", body, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Rule", "BR-014")]
    public async Task ShowsOnlyUnresolvedAlertsAboutTheAnimalNewestFirst()
    {
        var animal = await AnimalAsync("LV-1");
        var other = await AnimalAsync("LV-2");
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        var resolved = Alert.BoundaryBreach(animal.Id, Now.AddDays(-2));
        resolved.Resolve(Now.AddDays(-1));
        await AddAsync(resolved);
        var seen = Alert.BoundaryBreach(animal.Id, Now.AddHours(-1));
        seen.Acknowledge(Now.AddMinutes(-30));
        await AddAsync(seen);
        await AddAsync(Alert.BoundaryBreach(other.Id, Now));
        // About the collar it wears, not about the animal.
        await AddAsync(Alert.LowBattery(collar.Id, Now));
        await AddAsync(Alert.Offline(collar.Id, Now));

        var alerts = (await GetAsync(animal)).ActiveAlerts;

        Assert.Equal(
            [new LivestockAlert(seen.Id, "BoundaryBreach", Now.AddHours(-1), Now.AddMinutes(-30))], alerts);
    }

    [Fact]
    public async Task AnArchivedAnimalCanStillBeViewed()
    {
        var animal = new Domain.Livestock(_farm, "LV-9", LivestockType.Sheep);
        animal.Archive(Now.AddDays(-1));
        await AddAsync(animal);

        var detail = await GetAsync(animal);

        Assert.Equal(Now.AddDays(-1), detail.ArchivedAt);
        Assert.Empty((await ListAsync()).Items);
    }

    [Theory]
    [InlineData("999999")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("99999999999999999999")]
    public async Task AC005_4_AnUnknownAnimalIsAProblemNotAnError(string id)
    {
        await AnimalAsync();

        using var response = await Client.GetAsync(Address(id), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.True(problem.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task AFailedReadIsAProblemWithoutInternalDetail()
    {
        // Outside Development nothing is migrated, so there are no tables to read.
        using var factory = new ApiFactory();
        using var host = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = host.CreateClient();

        using var response = await client.GetAsync(Address(1), Token);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("SQLite", await response.Content.ReadAsStringAsync(Token), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AWriteBetweenTheQueriesIsNotSeen()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        var writer = new WriteAfterFirstQuery(async () =>
        {
            await ReportAsync(collar, animal, TimeSpan.Zero);
            await AddAsync(Alert.BoundaryBreach(animal.Id, Now));
        });
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>().AddInterceptors(writer);
        await using (var path = Context())
        {
            options.UsePastureTrackSqlite(path.Database.GetDbConnection().DataSource);
        }

        await using var context = new PastureTrackDbContext(options.Options);

        var during = await new GetLivestockHandler(context, new FixedTimeProvider(Now), Options.Create(new MonitoringSettings())).HandleAsync(animal.Id, Token);

        Assert.True(writer.Wrote);
        Assert.NotNull(during);
        Assert.Null(during.LastLocation);
        Assert.Empty(during.ActiveAlerts);
        var after = await GetAsync(animal);
        Assert.NotNull(after.LastLocation);
        Assert.Single(after.ActiveAlerts);
    }

    [Fact]
    public async Task ReadingChangesNothing()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.FromDays(1)); // stale and offline
        var before = await ContentsAsync();

        await GetAsync(animal);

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
        });
    }

    [Fact]
    public async Task TheOpenApiDocumentDescribesTheDetail()
    {
        var document = await Client.GetFromJsonAsync<JsonElement>(new Uri("/openapi/v1.json", UriKind.Relative), Token);

        var operation = document.GetProperty("paths").GetProperty("/api/v1/livestock/{id}").GetProperty("get");
        Assert.Equal("GetLivestock", operation.GetProperty("operationId").GetString());
        Assert.True(operation.GetProperty("responses").TryGetProperty("404", out _));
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

/// <summary>The development seed, where sixty collars have changed hands.</summary>
public sealed class SeededLivestockDetailTests(SeededHerd herd) : IClassFixture<SeededHerd>
{
    [Theory]
    [InlineData("LV-0001", "COL-1001")]
    [InlineData("LV-0002", "COL-1002")]
    [Trait("Rule", "BR-004")]
    public async Task ARotatedCollarsReadingsStayWithTheAnimalThatWoreIt(string identifier, string collar)
    {
        var token = TestContext.Current.CancellationToken;
        await using var context = herd.Context();
        var animal = await context.Livestock.SingleAsync(l => l.Identifier == identifier, token);
        var own = await context.Telemetry.Where(t => t.LivestockId == animal.Id)
            .OrderByDescending(t => t.RecordedAt).FirstAsync(token);

        var detail = await herd.Client.GetFromJsonAsync<LivestockDetailResponse>(
            new Uri($"/api/v1/livestock/{animal.Id}", UriKind.Relative), token);

        Assert.Equal(collar, detail?.Collar?.Identifier);
        Assert.Equal((own.Latitude, own.Longitude, own.RecordedAt),
            (detail?.LastLocation?.Latitude, detail?.LastLocation?.Longitude, detail?.LastLocation?.RecordedAt));
    }
}
