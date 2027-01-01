using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PastureTrack.Api.Features.Dashboard;
using PastureTrack.Api.Features.Devices;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// AC-007.1 to AC-007.4. Each test has its own database, holding a farm, and a clock fixed at
/// <see cref="LivestockApiFixture.Now"/>.
/// </summary>
public sealed class DeviceTests : LivestockApiFixture
{
    private static readonly TimeSpan Threshold = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private long _farm;
    private long _revision;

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

    private Task<DeviceAssignment> WearAsync(
        Device collar, Domain.Livestock animal, TimeSpan startedAgo, TimeSpan? endedAgo = null)
    {
        var assignment = new DeviceAssignment(collar.Id, animal.Id, Now - startedAgo);
        if (endedAgo is { } ago)
        {
            assignment.End(Now - ago);
        }

        return AddAsync(assignment);
    }

    /// <summary>
    /// Stores a reading as ingestion is designed to: attributed, recorded on the collar, and applied
    /// to the wearer's position, which only a newer recording moves.
    /// </summary>
    private async Task ReportAsync(Device collar, Domain.Livestock? wearer, TimeSpan recordedAgo,
        TimeSpan? receivedAgo = null, double latitude = -37.005, double battery = 80)
    {
        await using var context = Context();
        var device = await context.Devices.SingleAsync(d => d.Id == collar.Id, Token);
        var position = new GeoCoordinate(latitude, 145.005);
        var reading = new Telemetry(collar.Id, wearer?.Id, position, battery,
            Now - recordedAgo, Now - (receivedAgo ?? recordedAgo));
        device.RecordReading(reading);
        context.Add(reading);
        if (wearer is not null)
        {
            var animal = await context.Livestock.SingleAsync(l => l.Id == wearer.Id, Token);
            animal.ApplyLocation(position, reading.RecordedAt, ++_revision);
        }

        await context.SaveChangesAsync(Token);
    }

    private async Task MarkStaleAsync(Domain.Livestock animal)
    {
        await using var context = Context();
        var stored = await context.Livestock.SingleAsync(l => l.Id == animal.Id, Token);
        stored.MarkLocationStale(++_revision);
        await context.SaveChangesAsync(Token);
    }

    private static Uri Address(object id) => new($"/api/v1/devices/{id}", UriKind.Relative);

    private async Task<DeviceDetailResponse> GetAsync(Device collar) =>
        Assert.IsType<DeviceDetailResponse>(
            await Client.GetFromJsonAsync<DeviceDetailResponse>(Address(collar.Id), Token));

    private async Task<DeviceListResponse> DevicesAsync(string query = "") =>
        Assert.IsType<DeviceListResponse>(await Client.GetFromJsonAsync<DeviceListResponse>(
            new Uri($"/api/v1/devices?{query}", UriKind.Relative), Token));

    [Fact]
    public async Task AC007_1_ListsEachCollarWithItsWearerBatteryConnectivityAndLastReceipt()
    {
        var animal = await AnimalAsync("LV-0001", "Willow 1");
        var collar = await CollarAsync("COL-1001");
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.FromMinutes(1), battery: 78);

        var list = await DevicesAsync();

        Assert.Equal((1, 25, 1, "Australia/Perth"), (list.Page, list.PageSize, list.TotalCount, list.TimeZone));
        Assert.Equal(
            new DeviceListItem(collar.Id, "COL-1001", null, new DeviceWearer(animal.Id, "LV-0001", "Willow 1"), 78,
                IsLowBattery: false, "Online", Now.AddMinutes(-1)),
            Assert.Single(list.Items));
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task AC007_2_AnEndedAssignmentLeavesTheCollarUnassigned()
    {
        var collar = await CollarAsync();
        await WearAsync(collar, await AnimalAsync(), TimeSpan.FromDays(3), endedAgo: TimeSpan.FromDays(2));

        Assert.Null(Assert.Single((await DevicesAsync()).Items).Livestock);
        Assert.Null((await GetAsync(collar)).Livestock);
    }

    [Fact]
    [Trait("Rule", "BR-007")]
    public async Task AC007_3_AnUnassignedCollarThatNeverReportedAwaitsItsFirstSignal()
    {
        var detail = await GetAsync(await CollarAsync());

        Assert.Equal("AwaitingFirstSignal", detail.Connectivity);
        Assert.Null(detail.BatteryPercent);
        Assert.False(detail.IsLowBattery);
        Assert.Null(detail.LastReceivedAt);
        Assert.Null(detail.LastLocation);
    }

    [Theory]
    [InlineData(false, "AwaitingFirstSignal")]
    [InlineData(true, "Offline")]
    [Trait("Rule", "BR-007")]
    public async Task AC007_3_AnAssignedCollarThatNeverReportedIsOfflineOnlyBeyondTheThreshold(
        bool overdue, string connectivity)
    {
        var collar = await CollarAsync();
        await WearAsync(collar, await AnimalAsync(), overdue ? Threshold + Second : Threshold);

        var detail = await GetAsync(collar);

        Assert.Equal(connectivity, detail.Connectivity);
        Assert.Null(detail.BatteryPercent);
        Assert.Null(detail.LastReceivedAt);
        Assert.Null(detail.LastLocation);
        Assert.Equal(connectivity, Assert.Single((await DevicesAsync()).Items).Connectivity);
    }

    [Theory]
    [InlineData(20, false)]
    [InlineData(19.9, true)]
    [InlineData(0, true)]
    [Trait("Rule", "BR-006")]
    public async Task LowBatteryIsBelowTheThresholdAndZeroIsAReading(double battery, bool low)
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.Zero, battery: battery);

        var detail = await GetAsync(collar);

        Assert.Equal((battery, low), (detail.BatteryPercent, detail.IsLowBattery));
    }

    [Fact]
    [Trait("Rule", "BR-006")]
    [Trait("Rule", "BR-007")]
    public async Task TheFarmsOwnThresholdsApplyAndACollarCanBeOfflineAndLow()
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.FromMinutes(31), battery: 40);
        await using (var context = Context())
        {
            await context.Database.ExecuteSqlAsync(
                $"UPDATE Farms SET OfflineMinutes = 30, LowBatteryPercent = 50", Token);
        }

        var item = Assert.Single((await DevicesAsync()).Items);

        Assert.Equal(("Offline", true), (item.Connectivity, item.IsLowBattery));
    }

    [Theory]
    [InlineData(15 * 60, "Online", "Current")]
    [InlineData((15 * 60) + 1, "Offline", "Stale")]
    [Trait("Rule", "BR-007")]
    [Trait("Rule", "BR-013")]
    public async Task AC007_4_AnOfflineCollarsLocationIsStale(int silentSeconds, string connectivity, string freshness)
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.FromSeconds(silentSeconds));

        var detail = await GetAsync(collar);

        Assert.Equal(connectivity, detail.Connectivity);
        Assert.Equal(
            new DeviceLocation(-37.005, 145.005, Now.AddSeconds(-silentSeconds), freshness), detail.LastLocation);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task ReconnectingWithAnOlderReadingKeepsTheStaleMark()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.FromHours(1), latitude: -37.001);
        await MarkStaleAsync(animal);

        // Recorded before the position held, and uploaded now.
        await ReportAsync(collar, animal, TimeSpan.FromHours(2), receivedAgo: TimeSpan.Zero, latitude: -37.009);
        var detail = await GetAsync(collar);

        Assert.Equal("Online", detail.Connectivity);
        Assert.Equal(new DeviceLocation(-37.001, 145.005, Now.AddHours(-1), "Stale"), detail.LastLocation);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task ADelayedUploadRestoresConnectivityWithoutCallingItsPositionCurrent()
    {
        var animal = await AnimalAsync();
        var collar = await CollarAsync();
        await WearAsync(collar, animal, TimeSpan.FromDays(1));
        await ReportAsync(collar, animal, TimeSpan.FromHours(3), latitude: -37.001);
        await MarkStaleAsync(animal);

        // Newer than the position held, so it replaces it and its mark, but it is still two hours old.
        await ReportAsync(collar, animal, TimeSpan.FromHours(2), receivedAgo: TimeSpan.Zero, latitude: -37.002);
        var detail = await GetAsync(collar);

        Assert.Equal("Online", detail.Connectivity);
        Assert.Equal(new DeviceLocation(-37.002, 145.005, Now.AddHours(-2), "Current"), detail.LastLocation);
    }

    [Theory]
    [InlineData(15 * 60, "Current")]
    [InlineData((15 * 60) + 1, "Stale")]
    [Trait("Rule", "BR-013")]
    public async Task AnUnwornCollarThatWentSilentStaysStaleAfterUploadingOlderReadings(
        int silentSeconds, string freshness)
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.FromHours(1), latitude: -37.001);
        var reconnected = TimeSpan.FromHours(1) - TimeSpan.FromSeconds(silentSeconds);

        // Heard from again, then steadily until now, but only with readings older than the position held.
        await ReportAsync(collar, null, TimeSpan.FromHours(3), receivedAgo: reconnected, latitude: -37.009);
        for (var minutes = 40; minutes >= 0; minutes -= 10)
        {
            await ReportAsync(collar, null, TimeSpan.FromHours(2) + TimeSpan.FromMinutes(minutes),
                receivedAgo: TimeSpan.FromMinutes(minutes), latitude: -37.008);
        }

        var detail = await GetAsync(collar);

        Assert.Equal("Online", detail.Connectivity);
        Assert.Equal(new DeviceLocation(-37.001, 145.005, Now.AddHours(-1), freshness), detail.LastLocation);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task ASilenceBetweenTwoLateUploadsMarksThePositionUntilANewerOneArrives()
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.FromMinutes(40), latitude: -37.001);
        await ReportAsync(collar, null, TimeSpan.FromHours(2), receivedAgo: TimeSpan.FromMinutes(30));
        await ReportAsync(collar, null, TimeSpan.FromHours(3), receivedAgo: TimeSpan.FromMinutes(5));

        Assert.Equal("Stale", (await GetAsync(collar)).LastLocation?.Freshness);

        await ReportAsync(collar, null, TimeSpan.FromMinutes(1), latitude: -37.002);
        var detail = await GetAsync(collar);

        Assert.Equal((-37.002, "Current"), (detail.LastLocation?.Latitude, detail.LastLocation?.Freshness));
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    [Trait("Rule", "BR-013")]
    public async Task AReassignedCollarShowsItsOwnPositionButOnlyItsCurrentWearer()
    {
        var first = await AnimalAsync("LV-1");
        var second = await AnimalAsync("LV-2");
        var collar = await CollarAsync();
        await WearAsync(collar, first, TimeSpan.FromDays(1), endedAgo: TimeSpan.FromMinutes(5));
        await WearAsync(collar, second, TimeSpan.FromMinutes(5));
        await ReportAsync(collar, first, TimeSpan.FromMinutes(10), latitude: -37.001);

        var detail = await GetAsync(collar);

        Assert.Equal("LV-2", detail.Livestock?.Identifier);
        Assert.Equal(-37.001, detail.LastLocation?.Latitude);
        Assert.Equal("Current", detail.LastLocation?.Freshness);

        // The mark belongs to the reading, so it still applies although the collar has moved on.
        await MarkStaleAsync(first);
        Assert.Equal("Stale", (await GetAsync(collar)).LastLocation?.Freshness);
    }

    [Fact]
    public async Task AnUnassignedCollarThatReportsHasALocation()
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.Zero);

        var detail = await GetAsync(collar);

        Assert.Null(detail.Livestock);
        Assert.Equal(-37.005, detail.LastLocation?.Latitude);
    }

    [Fact]
    public async Task ACollarCannotHoldTwoReadingsRecordedAtTheSameTime()
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.FromMinutes(1), latitude: -37.001);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            ReportAsync(collar, null, TimeSpan.FromMinutes(1), receivedAgo: TimeSpan.Zero, latitude: -37.009));

        Assert.Equal(-37.001, (await GetAsync(collar)).LastLocation?.Latitude);
    }

    [Fact]
    public async Task ItemsAreOrderedByIdentifierAndPaged()
    {
        foreach (var identifier in new[] { "col-2", "COL-3", "COL-1" })
        {
            await CollarAsync(identifier);
        }

        Assert.Equal(["COL-1", "col-2"], (await DevicesAsync("pageSize=2")).Items.Select(i => i.Identifier));
        var second = await DevicesAsync("pageSize=2&page=2");
        Assert.Equal(["COL-3"], second.Items.Select(i => i.Identifier));
        Assert.Equal(3, second.TotalCount);
        Assert.Empty((await DevicesAsync("pageSize=2&page=3")).Items);
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("page=1000001", "page")]
    [InlineData("page=x", "page")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("pageSize=-1", "pageSize")]
    public async Task InvalidPagingIsAProblemNamingTheField(string query, string field)
    {
        using var response = await Client.GetAsync(new Uri($"/api/v1/devices?{query}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Theory]
    [InlineData("999999")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    public async Task AnUnknownCollarIsAProblem(string id)
    {
        using var response = await Client.GetAsync(Address(id), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ADatabaseWithNoCollarsListsNone()
    {
        var list = await DevicesAsync();

        Assert.Empty(list.Items);
        Assert.Equal(0, list.TotalCount);
    }

    [Fact]
    public async Task ADatabaseWithNoFarmListsNothingInUtc()
    {
        await using (var context = Context())
        {
            await context.Database.ExecuteSqlAsync($"DELETE FROM Farms", Token);
        }

        Assert.Equal("UTC", (await DevicesAsync()).TimeZone);
    }

    [Fact]
    public async Task AFailedReadIsAProblemWithoutInternalDetail()
    {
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
        await CollarAsync("COL-1");
        var writer = new WriteAfterFirstQuery(async () => await CollarAsync("COL-2"));
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>().AddInterceptors(writer);
        await using (var path = Context())
        {
            options.UsePastureTrackSqlite(path.Database.GetDbConnection().DataSource);
        }

        await using var context = new PastureTrackDbContext(options.Options);

        var during = await new ListDevicesHandler(context, new FixedTimeProvider(Now))
            .HandleAsync(new DeviceQuery(1, 25), Token);

        Assert.True(writer.Wrote);
        Assert.Equal(1, during.TotalCount);
        Assert.Single(during.Items);
        Assert.Equal(2, (await DevicesAsync()).TotalCount);
    }

    [Fact]
    public async Task ReadingChangesNothing()
    {
        var collar = await CollarAsync();
        await ReportAsync(collar, null, TimeSpan.FromDays(1));
        var before = await ContentsAsync();

        await DevicesAsync();
        await GetAsync(collar);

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
    public async Task TheClassificationsAgreeWithTheDashboardIncludingOverdueCollars()
    {
        var animals = new[] { await AnimalAsync("LV-1"), await AnimalAsync("LV-2") };
        await WearAsync(await CollarAsync("COL-1"), animals[0], Threshold + Second); // overdue
        await WearAsync(await CollarAsync("COL-2"), animals[1], Threshold); // still awaiting
        await CollarAsync("COL-3"); // unassigned and never heard from
        await ReportAsync(await CollarAsync("COL-4"), null, Threshold, battery: 19.9);
        await ReportAsync(await CollarAsync("COL-5"), null, Threshold + Second, battery: 20);

        await AssertDashboardAgreesAsync(this);
    }

    internal static async Task AssertDashboardAgreesAsync(LivestockApiFixture herd)
    {
        var token = TestContext.Current.CancellationToken;
        var items = new List<DeviceListItem>();
        DeviceListResponse page;
        var number = 1;
        do
        {
            page = (await herd.Client.GetFromJsonAsync<DeviceListResponse>(
                new Uri($"/api/v1/devices?pageSize=100&page={number++}", UriKind.Relative), token))!;
            items.AddRange(page.Items);
        }
        while (items.Count < page.TotalCount);

        var dashboard = await herd.Client.GetFromJsonAsync<DashboardResponse>(
            new Uri("/api/v1/dashboard", UriKind.Relative), token);

        Assert.Equal(
            dashboard?.DeviceHealth,
            new DeviceHealth(
                items.Count,
                items.Count(i => i.Connectivity == "Online"),
                items.Count(i => i.Connectivity == "Offline"),
                items.Count(i => i.IsLowBattery),
                items.Count(i => i.Connectivity == "AwaitingFirstSignal")));
    }

    [Fact]
    public async Task TheOpenApiDocumentDescribesTheDevices()
    {
        var document = await Client.GetFromJsonAsync<JsonElement>(new Uri("/openapi/v1.json", UriKind.Relative), Token);

        var paths = document.GetProperty("paths");
        Assert.Equal("ListDevices", paths.GetProperty("/api/v1/devices").GetProperty("get").GetProperty("operationId").GetString());
        Assert.True(paths.GetProperty("/api/v1/devices/{id}").GetProperty("get").GetProperty("responses")
            .TryGetProperty("404", out _));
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

/// <summary>The development seed: 510 collars.</summary>
public sealed class SeededDeviceTests(SeededHerd herd) : IClassFixture<SeededHerd>
{
    [Fact]
    public async Task EveryCollarIsListedOnceAndAgreesWithTheDashboard()
    {
        var token = TestContext.Current.CancellationToken;
        var seen = new List<DeviceListItem>();
        for (var page = 1; page <= 6; page++)
        {
            seen.AddRange((await herd.Client.GetFromJsonAsync<DeviceListResponse>(
                new Uri($"/api/v1/devices?pageSize=100&page={page}", UriKind.Relative), token))!.Items);
        }

        Assert.Equal(510, seen.Select(i => i.Id).Distinct().Count());
        Assert.Equal(20, seen.Count(i => i.Livestock is null));
        await DeviceTests.AssertDashboardAgreesAsync(herd);
    }
}
