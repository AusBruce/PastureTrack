using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Features.Paddocks;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Seeding;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>A migrated database behind the real application, with a clock fixed at <see cref="Now"/>.</summary>
public abstract class LivestockApiFixture : IAsyncLifetime
{
    internal static readonly DateTime Now = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory = new();
    private WebApplicationFactory<Program>? _host;

    public HttpClient Client { get; private set; } = null!;

    internal PastureTrackDbContext Context()
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(_factory.DatabasePath);
        return new PastureTrackDbContext(options.Options);
    }

    internal string DatabaseFile => _factory.DatabasePath;

    internal IServiceProvider Services => _factory.Services;

    /// <summary>A second client of the same application, whose traffic passes through the handler.</summary>
    internal HttpClient ClientThrough(DelegatingHandler handler) => _host!.CreateDefaultClient(handler);

    /// <summary>Settings a test class needs the application to start with.</summary>
    protected virtual void Configure(IWebHostBuilder builder)
    {
    }

    public async ValueTask InitializeAsync()
    {
        var host = _factory.WithWebHostBuilder(builder =>
        {
            Configure(builder);
            builder.ConfigureTestServices(
                services => services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now)));
        });
        _host = host;
        Client = host.CreateClient();
        await using (var context = Context())
        {
            await context.Database.MigrateAsync();
        }

        await ArrangeAsync();
    }

    protected abstract Task ArrangeAsync();

    public ValueTask DisposeAsync()
    {
        _host?.Dispose();
        _factory.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    internal async Task<LivestockListResponse> ListAsync(string query = "")
    {
        var response = await Client.GetFromJsonAsync<LivestockListResponse>(
            new Uri($"/api/v1/livestock?{query}", UriKind.Relative), TestContext.Current.CancellationToken);
        return Assert.IsType<LivestockListResponse>(response);
    }

    internal async Task<string[]> IdentifiersAsync(string query = "") =>
        [.. (await ListAsync(query)).Items.Select(item => item.Identifier)];
}

/// <summary>
/// Eight animals, one archived, chosen so that every rule has a case:
/// CT-01 Bella, North, online, breach alert; CT-02 bella, South, offline; CT-03 no name, North, awaiting;
/// CT-04 Zed, no paddock, never reported and overdue; SH-05 50%_x, South, no collar (history only);
/// SH-06 no name, no paddock, no collar, resolved alert; SH-07 Amy, North, online, collar alert only;
/// CT-99 archived.
/// </summary>
public sealed class SmallHerd : LivestockApiFixture
{
    internal long North { get; private set; }

    internal long South { get; private set; }

    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync();

        GeoCoordinate[] square = [new(-37, 145), new(-37, 145.01), new(-37.01, 145.01), new(-37.01, 145)];
        var north = new Paddock(farm.Id, "north", square);
        var south = new Paddock(farm.Id, "South", square);

        Livestock Animal(string id, LivestockType type, string? name = null) => new(farm.Id, id, type, name);
        var animals = new[]
        {
            Animal("CT-01", LivestockType.Cattle, "Bella"),
            Animal("CT-02", LivestockType.Cattle, "bella"),
            Animal("CT-03", LivestockType.Cattle),
            Animal("CT-04", LivestockType.Cattle, "Zed"),
            Animal("SH-05", LivestockType.Sheep, "50%_x"),
            Animal("SH-06", LivestockType.Sheep),
            Animal("SH-07", LivestockType.Sheep, "Amy"),
            Animal("CT-99", LivestockType.Cattle, "Bella"),
        };
        animals[7].Archive(Now);
        var collars = Enumerable.Range(1, 6).Select(n => new Device(farm.Id, $"COL-{n}")).ToArray();
        context.AddRange(north, south);
        context.AddRange(animals);
        context.AddRange(collars);
        await context.SaveChangesAsync();
        (North, South) = (north.Id, south.Id);

        void Report(int collar, TimeSpan ago) => collars[collar].RecordReading(new Telemetry(
            collars[collar].Id, null, new GeoCoordinate(-37, 145), 80, Now - ago, Now - ago));
        Report(0, TimeSpan.FromMinutes(15)); // exactly the threshold: online
        Report(1, TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        Report(4, TimeSpan.Zero);

        DeviceAssignment Worn(int collar, int animal, TimeSpan ago) =>
            new(collars[collar].Id, animals[animal].Id, Now - ago);
        var sheepHistory = Worn(4, 4, TimeSpan.FromDays(9)); // now on SH-07
        sheepHistory.End(Now.AddDays(-8));
        context.AddRange(
            Worn(0, 0, TimeSpan.FromDays(1)),
            Worn(1, 1, TimeSpan.FromDays(1)),
            Worn(2, 2, TimeSpan.FromMinutes(15)),
            Worn(3, 3, TimeSpan.FromMinutes(16)),
            sheepHistory,
            Worn(4, 6, TimeSpan.FromDays(1)));

        var moved = new PaddockAssignment(south.Id, animals[0].Id, Now.AddDays(-9));
        moved.End(Now.AddDays(-8));
        context.Add(moved);
        foreach (var (animal, paddock) in new[] { (0, north), (1, south), (2, north), (4, south), (6, north), (7, north) })
        {
            context.Add(new PaddockAssignment(paddock.Id, animals[animal].Id, Now.AddDays(-7)));
        }

        var resolved = Alert.BoundaryBreach(animals[5].Id, Now.AddDays(-1));
        resolved.Resolve(Now);
        context.AddRange(Alert.BoundaryBreach(animals[0].Id, Now), resolved, Alert.LowBattery(collars[4].Id, Now));
        await context.SaveChangesAsync();
    }
}

/// <summary>FR-006 rules on the small herd.</summary>
public sealed class LivestockListTests(SmallHerd herd) : IClassFixture<SmallHerd>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC005_1_ListsEveryAnimalThatIsNotArchivedOnceInIdentifierOrder()
    {
        var list = await herd.ListAsync();

        Assert.Equal((1, 25, 7), (list.Page, list.PageSize, list.TotalCount));
        Assert.Equal(
            ["CT-01", "CT-02", "CT-03", "CT-04", "SH-05", "SH-06", "SH-07"],
            list.Items.Select(i => i.Identifier));
        var first = list.Items[0];
        Assert.Equal(
            new LivestockListItem(first.Id, "CT-01", "Bella", "Cattle", herd.North, "north", "COL-1", CollarStatus.Online, 1, first.PaddockAssignmentId),
            first);
        await using (var context = herd.Context())
        {
            var open = await context.PaddockAssignments.SingleAsync(
                a => a.LivestockId == first.Id && a.EndedAt == null, Token);
            Assert.Equal(open.Id, first.PaddockAssignmentId);
        }

        var bare = list.Items[5];
        Assert.Equal(
            new LivestockListItem(bare.Id, "SH-06", null, "Sheep", null, null, null, CollarStatus.Unassigned, 0, null),
            bare);
    }

    [Theory]
    [InlineData("search=ct-0", "CT-01,CT-02,CT-03,CT-04")]
    [InlineData("search=BELLA", "CT-01,CT-02")]
    [InlineData("search=%20ell%20", "CT-01,CT-02")]
    [InlineData("search=%25", "SH-05")] // a literal per cent sign, not "anything"
    [InlineData("search=_", "SH-05")]
    [InlineData("search=%5C", "")]
    [InlineData("search=%27%20OR%201%3D1", "")]
    [InlineData("type=sheep", "SH-05,SH-06,SH-07")]
    [InlineData("collarStatus=Online", "CT-01,SH-07")]
    [InlineData("collarStatus=Offline", "CT-02,CT-04")]
    [InlineData("collarStatus=AwaitingFirstSignal", "CT-03")]
    [InlineData("collarStatus=Unassigned", "SH-05,SH-06")]
    [InlineData("alertState=Active", "CT-01")]
    [InlineData("alertState=None", "CT-02,CT-03,CT-04,SH-05,SH-06,SH-07")]
    [InlineData("search=bella&type=Cattle&collarStatus=Offline&alertState=None", "CT-02")]
    public async Task AC006_1_2_SearchAndFiltersCombine(string query, string expected)
    {
        var list = await herd.ListAsync(query);

        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries), list.Items.Select(i => i.Identifier));
        Assert.Equal(list.Items.Count, list.TotalCount);
    }

    [Fact]
    public async Task AC006_2_FiltersByTheCurrentPaddockOnly()
    {
        // CT-01 was once in South, and the archived animal is in north.
        Assert.Equal(["CT-02", "SH-05"], await herd.IdentifiersAsync($"paddockId={herd.South}"));
        Assert.Equal(["CT-01", "CT-03", "SH-07"], await herd.IdentifiersAsync($"paddockId={herd.North}"));
        Assert.Empty(await herd.IdentifiersAsync("paddockId=999999"));
    }

    [Theory]
    [InlineData("identifier", "CT-01,CT-02,CT-03,CT-04,SH-05,SH-06,SH-07")]
    [InlineData("-identifier", "SH-07,SH-06,SH-05,CT-04,CT-03,CT-02,CT-01")]
    [InlineData("name", "SH-05,SH-07,CT-01,CT-02,CT-04,CT-03,SH-06")]
    [InlineData("-name", "CT-04,CT-01,CT-02,SH-07,SH-05,CT-03,SH-06")]
    [InlineData("paddock", "CT-01,CT-03,SH-07,CT-02,SH-05,CT-04,SH-06")]
    [InlineData("-paddock", "CT-02,SH-05,CT-01,CT-03,SH-07,CT-04,SH-06")]
    public async Task AC006_3_SortsWithMissingValuesLastAndTiesByIdentifier(string sort, string expected)
    {
        Assert.Equal(expected.Split(','), await herd.IdentifiersAsync($"sort={sort}"));
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("page=-1", "page")]
    [InlineData("page=1.5", "page")]
    [InlineData("page=1000001", "page")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("sort=type", "sort")]
    [InlineData("sort=-", "sort")]
    [InlineData("type=Goat", "type")]
    [InlineData("type=1", "type")]
    [InlineData("collarStatus=Lost", "collarStatus")]
    [InlineData("alertState=Open", "alertState")]
    [InlineData("paddockId=0", "paddockId")]
    [InlineData("paddockId=north", "paddockId")]
    public async Task InvalidParametersAreProblemsNamingTheField(string query, string field)
    {
        using var response = await herd.Client.GetAsync(new Uri($"/api/v1/livestock?{query}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
        Assert.True(problem.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task ASearchTermOverTheLimitIsRefused()
    {
        using var response = await herd.Client.GetAsync(
            new Uri($"/api/v1/livestock?search={new string('a', 101)}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task BlankParametersMeanTheDefaults()
    {
        var list = await herd.ListAsync("search=%20&type=&sort=&page=&pageSize=&paddockId=");

        Assert.Equal((1, 25, 7), (list.Page, list.PageSize, list.TotalCount));
    }

    [Fact]
    public async Task AC006_4_PagesDoNotOverlapAndAPageBeyondTheEndIsEmpty()
    {
        Assert.Equal(["CT-01", "CT-02", "CT-03"], await herd.IdentifiersAsync("pageSize=3"));
        Assert.Equal(["SH-07"], await herd.IdentifiersAsync("pageSize=3&page=3"));
        var beyond = await herd.ListAsync("pageSize=3&page=4");
        Assert.Empty(beyond.Items);
        Assert.Equal(7, beyond.TotalCount);
    }

    [Fact]
    public async Task TheStatusShownMatchesTheStatusFilter()
    {
        var all = (await herd.ListAsync()).Items;

        foreach (var status in Enum.GetValues<CollarStatus>())
        {
            Assert.Equal(
                all.Where(i => i.CollarStatus == status).Select(i => i.Identifier),
                await herd.IdentifiersAsync($"collarStatus={status}"));
        }
    }

    [Fact]
    public async Task TheStatusIsSentAsAName()
    {
        var body = await herd.Client.GetStringAsync(new Uri("/api/v1/livestock", UriKind.Relative), Token);

        Assert.Contains("\"collarStatus\":\"AwaitingFirstSignal\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaddocksAreListedForTheFilterByName()
    {
        var paddocks = await herd.Client.GetFromJsonAsync<PaddockOption[]>(
            new Uri("/api/v1/paddocks", UriKind.Relative), Token);

        // CT-99 is archived, so its row does not count.
        Assert.Equal(
            [new PaddockOption(herd.North, "north", 3), new PaddockOption(herd.South, "South", 2)], Assert.IsType<PaddockOption[]>(paddocks));
    }
}

public sealed class SeededHerd : LivestockApiFixture
{
    protected override async Task ArrangeAsync() =>
        Assert.True(await new DemoDataSeeder(
            Services.GetRequiredService<SqliteTransactionRunner>(), new FixedTimeProvider(Now)).SeedAsync());
}

/// <summary>NFR-005: the development data, with more than 500 animals.</summary>
public sealed class SeededLivestockListTests(SeededHerd herd) : IClassFixture<SeededHerd>
{
    [Theory]
    [InlineData("", 520)]
    [InlineData("type=Cattle", 312)]
    [InlineData("type=Sheep", 208)]
    [InlineData("alertState=Active", 6)]
    [InlineData("alertState=None", 514)]
    public async Task CountsTheSeededHerd(string query, int expected)
    {
        Assert.Equal(expected, (await herd.ListAsync(query)).TotalCount);
    }

    [Theory]
    [InlineData("identifier")]
    [InlineData("-name")]
    [InlineData("paddock")]
    public async Task EveryAnimalAppearsExactlyOnceAcrossThePages(string sort)
    {
        var seen = new List<long>();
        for (var page = 1; page <= 6; page++)
        {
            seen.AddRange((await herd.ListAsync($"sort={sort}&pageSize=100&page={page}")).Items.Select(i => i.Id));
        }

        Assert.Equal(520, seen.Count);
        Assert.Equal(520, seen.Distinct().Count());
    }

    [Fact]
    public async Task TheStatusFiltersDivideTheHerd()
    {
        var total = 0;
        foreach (var status in Enum.GetValues<CollarStatus>())
        {
            total += (await herd.ListAsync($"collarStatus={status}")).TotalCount;
        }

        await using var context = herd.Context();
        Assert.Equal(520, total);
        Assert.Equal(
            await context.DeviceAssignments.CountAsync(a => a.EndedAt == null, TestContext.Current.CancellationToken),
            520 - (await herd.ListAsync("collarStatus=Unassigned")).TotalCount);
    }
}

public sealed class AccentedNames : LivestockApiFixture
{
    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync();
        context.AddRange(
            new Domain.Livestock(farm.Id, "CT-É1", LivestockType.Cattle, "Éclair"),
            new Domain.Livestock(farm.Id, "CT-2", LivestockType.Cattle, "Zoë"),
            new Domain.Livestock(farm.Id, "CT-3", LivestockType.Cattle, "zara"),
            new Domain.Livestock(farm.Id, "CT-4", LivestockType.Cattle, "ébène"));
        await context.SaveChangesAsync();
    }
}

/// <summary>AC-006.1: case is ignored for any letter, not only ASCII.</summary>
public sealed class AccentedSearchTests(AccentedNames herd) : IClassFixture<AccentedNames>
{
    [Theory]
    [InlineData("éclair", "CT-É1")]
    [InlineData("ÉCLAIR", "CT-É1")]
    [InlineData("ZOË", "CT-2")]
    [InlineData("zoe\u0308", "CT-2")] // the same letter typed as e and a combining mark
    [InlineData("ct-é", "CT-É1")]
    public async Task AC006_1_SearchIgnoresTheCaseOfAccentedLetters(string term, string expected)
    {
        Assert.Equal([expected], await herd.IdentifiersAsync($"search={Uri.EscapeDataString(term)}"));
    }

    [Fact]
    public async Task AC006_3_NamesSortWithoutRegardToCase()
    {
        // Character by character, so accented letters follow z.
        Assert.Equal(["CT-3", "CT-2", "CT-4", "CT-É1"], await herd.IdentifiersAsync("sort=name"));
    }
}
