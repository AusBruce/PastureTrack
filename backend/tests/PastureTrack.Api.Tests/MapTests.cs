using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Features.Devices;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Features.Map;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// AC-003.1 to AC-003.4, AC-020.2 and the five-minute freshness proposed for Q3, with the default
/// settings and a clock fixed at <see cref="LivestockApiFixture.Now"/>.
/// </summary>
public sealed class MapTests : LivestockApiFixture
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private long _farm;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Perth", "data-1");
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

    /// <summary>An animal wearing a collar, with a position recorded and received the given time ago.</summary>
    private async Task<(Domain.Livestock Animal, Device Collar)> TrackedAsync(
        string identifier, TimeSpan recordedAgo, TimeSpan? receivedAgo = null, bool wearing = true,
        bool archived = false)
    {
        var animal = new Domain.Livestock(_farm, identifier, LivestockType.Cattle);
        var position = new GeoCoordinate(-37.005, 145.005);
        animal.ApplyLocation(position, Now - recordedAgo, 1);
        if (archived)
        {
            animal.Archive(Now.AddMinutes(-1));
        }

        await AddAsync(animal);
        var collar = await AddAsync(new Device(_farm, $"COL-{identifier}"));
        var assignment = new DeviceAssignment(collar.Id, animal.Id, Now.AddDays(-1));
        if (!wearing)
        {
            assignment.End(Now.AddMinutes(-1));
        }

        await AddAsync(assignment);
        await using var context = Context();
        var device = await context.Devices.FindAsync([collar.Id], Token);
        var reading = new Telemetry(collar.Id, animal.Id, position, 80, Now - recordedAgo,
            Now - (receivedAgo ?? recordedAgo));
        device!.RecordReading(reading);
        context.Add(reading);
        await context.SaveChangesAsync(Token);
        return (animal, collar);
    }

    private async Task<MapPositionsResponse> MapAsync() =>
        (await Client.GetFromJsonAsync<MapPositionsResponse>("/api/v1/map/positions", Json, Token))!;

    [Fact]
    public async Task AC003_1_And_4_PlotsTheHerdThatHasAPositionAndCountsTheRest()
    {
        var (animal, _) = await TrackedAsync("LV-2", TimeSpan.FromMinutes(1));
        await AddAsync(new Domain.Livestock(_farm, "LV-1", LivestockType.Sheep, "Never seen"));
        await TrackedAsync("LV-3", TimeSpan.FromMinutes(1), archived: true, wearing: false);

        var map = await MapAsync();

        Assert.Equal(("data-1", "Australia/Perth", Now, 5, 2, 1),
            (map.DataSetId, map.TimeZone, map.GeneratedAt, map.FreshnessMinutes, map.ActiveAnimals,
                map.WithoutLocation));
        // The archived animal is neither plotted nor counted (AC-020.2).
        Assert.Equal(
            new MapPosition(animal.Id, "LV-2", null, "Cattle", -37.005, 145.005, Now.AddMinutes(-1), false,
                CollarStatus.Online, "COL-LV-2", 1),
            Assert.Single(map.Items));
    }

    [Theory]
    [Trait("Rule", "BR-013")]
    [InlineData(5 * 60, false)] // exactly the window is current
    [InlineData((5 * 60) + 1, true)]
    public async Task APositionIsCurrentForFiveMinutesAfterItWasRecordedOnEveryView(int ageSeconds, bool stale)
    {
        var (animal, collar) = await TrackedAsync("LV-1", TimeSpan.FromSeconds(ageSeconds));

        Assert.Equal(stale, Assert.Single((await MapAsync()).Items).IsStale);
        var detail = await Client.GetFromJsonAsync<LivestockDetailResponse>($"/api/v1/livestock/{animal.Id}", Json, Token);
        Assert.Equal(stale, detail!.LastLocation!.IsStale);
        var device = await Client.GetFromJsonAsync<DeviceDetailResponse>($"/api/v1/devices/{collar.Id}", Json, Token);
        Assert.Equal(stale ? "Stale" : "Current", device!.LastLocation!.Freshness);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task AnOldPositionReceivedJustNowIsOnlineButStale()
    {
        await TrackedAsync("LV-1", TimeSpan.FromHours(1), receivedAgo: TimeSpan.Zero);

        var position = Assert.Single((await MapAsync()).Items);

        Assert.Equal((CollarStatus.Online, true), (position.CollarStatus, position.IsStale));
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task AfterItsCollarIsRemovedAnAnimalStaysWhereItWasLastSeenMarkedStale()
    {
        await TrackedAsync("LV-1", TimeSpan.FromMinutes(1), wearing: false);

        var position = Assert.Single((await MapAsync()).Items);

        Assert.Equal((CollarStatus.Unassigned, (string?)null, true, -37.005),
            (position.CollarStatus, position.CollarIdentifier, position.IsStale, position.Latitude));
    }

    [Fact]
    public async Task AnAnimalGivenACollarThatReportedElsewhereHasNoPositionOfItsOwn()
    {
        var (_, collar) = await TrackedAsync("LV-1", TimeSpan.FromMinutes(1), wearing: false);
        var next = await AddAsync(new Domain.Livestock(_farm, "LV-2", LivestockType.Cattle));
        await AddAsync(new DeviceAssignment(collar.Id, next.Id, Now));

        var map = await MapAsync();

        Assert.Equal(1, map.WithoutLocation);
        Assert.Equal("LV-1", Assert.Single(map.Items).Identifier);
    }

    [Fact]
    public async Task ConfigurationNamesTheTileProviderItsAttributionAndTheRefreshInterval()
    {
        var config = await Client.GetFromJsonAsync<ConfigResponse>("/api/v1/config", Json, Token);

        Assert.Equal(
            new ConfigResponse(new MapTiles("https://tile.openstreetmap.org/{z}/{x}/{y}.png",
                "© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright", 19), 10, 30, false),
            config);
    }

    [Fact]
    public async Task ReadingChangesNothing()
    {
        var (animal, collar) = await TrackedAsync("LV-1", TimeSpan.FromHours(2));
        async Task<object> StoredAsync()
        {
            await using var context = Context();
            var stored = await context.Livestock.FindAsync([animal.Id], Token);
            var device = await context.Devices.FindAsync([collar.Id], Token);
            var revision = (await context.Farms.FindAsync([_farm], Token))!.LiveRevision;
            return (stored!.LiveRevision, stored.LocationStale, stored.Version, device!.LastReceivedAt, revision);
        }

        var before = await StoredAsync();

        Assert.Equal(HttpStatusCode.OK,
            (await Client.GetAsync(new Uri("/api/v1/map/positions", UriKind.Relative), Token)).StatusCode);

        Assert.Equal(before, await StoredAsync());
    }
}

/// <summary>AC-004.1 to AC-004.3: stored vertices and assigned counts.</summary>
public sealed class MapPaddockTests : LivestockApiFixture
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private long _farm;

    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Perth", "data-1");
        context.Add(farm);
        await context.SaveChangesAsync();
        _farm = farm.Id;
    }

    private async Task<MapPaddock[]> PaddocksAsync() =>
        (await Client.GetFromJsonAsync<MapPaddock[]>("/api/v1/map/paddocks", Token))!;

    [Fact]
    public async Task AC004_3_WithNoneDefinedTheListIsEmpty() => Assert.Empty(await PaddocksAsync());

    [Fact]
    public async Task AC004_1_And_2_ReturnsTheStoredVerticesInOrderAndCountsOnlyCurrentAssignments()
    {
        GeoCoordinate[] vertices = [new(-37, 145), new(-37, 145.01), new(-37.01, 145.01), new(-37.01, 145)];
        await using (var context = Context())
        {
            var north = new Paddock(_farm, "North", vertices);
            var empty = new Paddock(_farm, "Empty", vertices);
            var animals = Enumerable.Range(1, 4)
                .Select(i => new Domain.Livestock(_farm, $"LV-{i}", LivestockType.Cattle))
                .ToArray();
            animals[3].Archive(Now);
            context.AddRange(north, empty);
            context.AddRange(animals);
            await context.SaveChangesAsync(Token);
            var left = new PaddockAssignment(north.Id, animals[2].Id, Now.AddDays(-2));
            left.End(Now.AddDays(-1));
            context.AddRange(
                new PaddockAssignment(north.Id, animals[0].Id, Now.AddDays(-2)),
                new PaddockAssignment(north.Id, animals[1].Id, Now.AddDays(-2)),
                left,
                new PaddockAssignment(north.Id, animals[3].Id, Now.AddDays(-2)));
            await context.SaveChangesAsync(Token);
        }

        var paddocks = await PaddocksAsync();

        Assert.Equal([("Empty", 0), ("North", 2)], paddocks.Select(p => (p.Name, p.AssignedAnimals)));
        Assert.Equal(vertices.Select(v => new MapVertex(v.Latitude, v.Longitude)), paddocks[1].Boundary);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[{\"latitude\":-37},{\"latitude\":-37.1},{\"latitude\":-37.2}]")] // no longitude, not zero
    [InlineData("[{\"latitude\":-97,\"longitude\":1},{\"latitude\":1,\"longitude\":2},{\"latitude\":2,\"longitude\":1}]")]
    public async Task ABoundaryThatCannotBeDrawnIsNullNotGuessed(string stored)
    {
        await using (var context = Context())
        {
            context.Add(new Paddock(_farm, "North", [new(0, 0), new(0, 1), new(1, 1)]));
            await context.SaveChangesAsync(Token);
            await context.Database.ExecuteSqlAsync($"UPDATE Paddocks SET BoundaryJson = {stored}", Token);
        }

        var paddock = Assert.Single(await PaddocksAsync());

        Assert.Equal(("North", null), (paddock.Name, paddock.Boundary));
    }
}
