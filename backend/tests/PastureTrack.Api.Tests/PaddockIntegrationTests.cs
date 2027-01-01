using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PastureTrack.Api.Infrastructure.Simulation;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>What the simulator makes of paddock changes. The fixture's animals start in "North".</summary>
public sealed class PaddockSimulationTests : TelemetryFixture
{
    private const double Step = 0.00061; // the longest step the simulator takes, and rounding

    private async Task<List<Telemetry>> ReportAsync(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Clock.Now = Clock.Now.AddSeconds(30);
            await Simulator.SetScenarioAsync("COL-A", SimulatorScenario.Normal, Token);
        }

        return await ReadingsAsync();
    }

    private async Task<long> AddPaddockAsync(string name, params GeoCoordinate[] corners)
    {
        await using var context = Context();
        var paddock = new Paddock((await context.Farms.SingleAsync(Token)).Id, name, corners);
        context.Add(paddock);
        await context.SaveChangesAsync(Token);
        return paddock.Id;
    }

    private async Task MoveAsync(long animal, long paddock)
    {
        await using var context = Context();
        (await context.PaddockAssignments.SingleAsync(a => a.LivestockId == animal && a.EndedAt == null, Token))
            .End(Clock.Now);
        await context.SaveChangesAsync(Token);
        context.Add(new PaddockAssignment(paddock, animal, Clock.Now));
        await context.SaveChangesAsync(Token);
    }

    private static void AssertNoJump(IReadOnlyList<Telemetry> readings) =>
        Assert.All(readings.Zip(readings.Skip(1)), pair =>
        {
            Assert.True(Math.Abs(pair.Second.Latitude - pair.First.Latitude) <= Step);
            Assert.True(Math.Abs(pair.Second.Longitude - pair.First.Longitude) <= Step);
        });

    [Fact]
    public async Task ANewlyAssignedPaddockIsWalkedToAndNotJumpedTo()
    {
        var before = await ReportAsync(1);
        // A few hundred metres east of North.
        var east = await AddPaddockAsync("East",
            new(-37, 145.014), new(-37, 145.018), new(-37.01, 145.018), new(-37.01, 145.014));
        Clock.Now = Clock.Now.AddSeconds(30);

        await MoveAsync(A, east);

        // Moving an animal records nothing by itself.
        Assert.Equal(before.Count, (await ReadingsAsync()).Count);
        var readings = await ReportAsync(30);
        AssertNoJump(readings);
        Assert.InRange(readings[^1].Longitude, 145.014, 145.018);
        Assert.Equal(before[0].Latitude, readings[0].Latitude);
    }

    [Fact]
    public async Task AnAnimalReachesAndStaysInAPaddockWhoseCornersAverageLiesOutsideIt()
    {
        await ReportAsync(1);
        // An L whose foot is on the far side, so that the walk from North does not cross it on the way to
        // the average of its corners, which lies in the notch.
        GeoCoordinate[] corners =
        [
            new(-37.02, 145), new(-37.02, 145.002), new(-37.038, 145.002),
            new(-37.038, 145.02), new(-37.04, 145.02), new(-37.04, 145),
        ];
        var shape = await AddPaddockAsync("L", corners);
        await MoveAsync(A, shape);

        var readings = await ReportAsync(90);

        AssertNoJump(readings);
        // In the leg or the foot of the L, and it stays there.
        Assert.All(readings.TakeLast(20), r => Assert.True(
            (r.Latitude is <= -37.02 and >= -37.04 && r.Longitude is >= 145 and <= 145.002)
            || (r.Latitude is <= -37.038 and >= -37.04 && r.Longitude is >= 145 and <= 145.02),
            $"{r.Latitude}, {r.Longitude} is outside the paddock"));
    }

    [Fact]
    public async Task ReadingsArrivingWhilePaddocksChangeAreAllStoredAgainstTheirWearer()
    {
        var other = await AddPaddockAsync("Other", new(-37, 145.02), new(-37, 145.03), new(-37.01, 145.025));
        long version = 0;

        var ingesting = Task.Run(async () =>
        {
            for (var i = 0; i < 25; i++)
            {
                var result = await IngestAsync(Reading("COL-A", Start.AddSeconds(i - 60)));
                Assert.Equal(1, result.Accepted);
            }
        }, Token);
        for (var i = 0; i < 10; i++)
        {
            using var edit = await Client.PutAsJsonAsync($"/api/v1/paddocks/{other}", new
            {
                name = $"Other {i}",
                boundary = Square.Select(v => new { v.Latitude, v.Longitude }),
                version = version++,
            }, Token);
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
            using var move = await Client.PostAsJsonAsync("/api/v1/paddock-assignments/end", new
            {
                assignmentIds = new[] { await OpenAssignmentAsync(A) },
            }, Token);
            Assert.Equal(HttpStatusCode.OK, move.StatusCode);
            Clock.Now = Clock.Now.AddSeconds(1);
            using var back = await Client.PostAsJsonAsync("/api/v1/paddock-assignments", new
            {
                paddockId = other,
                animals = new[] { new { livestockId = A } },
            }, Token);
            Assert.Equal(HttpStatusCode.OK, back.StatusCode);
            Clock.Now = Clock.Now.AddSeconds(1);
        }

        await ingesting;
        var readings = await ReadingsAsync();
        Assert.Equal(25, readings.Count);
        Assert.All(readings, r => Assert.Equal((long?)A, r.LivestockId));
    }

    private async Task<long> OpenAssignmentAsync(long animal)
    {
        await using var context = Context();
        return (await context.PaddockAssignments.SingleAsync(a => a.LivestockId == animal && a.EndedAt == null, Token)).Id;
    }

    [Fact]
    public async Task ARetiredPaddockIsNoLongerPartOfTheFarm()
    {
        foreach (var name in new[] { "Old", "Older" })
        {
            var id = await AddPaddockAsync(name, new(-30, 140), new(-30, 140.01), new(-30.01, 140.01));
            await using var context = Context();
            (await context.Paddocks.SingleAsync(p => p.Id == id, Token)).Retire(Start);
            await context.SaveChangesAsync(Token);
        }

        // COL-B is on no animal and has never reported, so it is placed somewhere on the farm.
        await Simulator.SetScenarioAsync("COL-B", SimulatorScenario.Normal, Token);

        var reading = Assert.Single(await ReadingsAsync());
        Assert.InRange(reading.Latitude, -37.01, -37);
    }
}

/// <summary>A database from before paddock management takes the new column and keeps its rows.</summary>
public sealed class PaddockMigrationTests
{
    [Fact]
    public async Task AnExistingDatabaseIsUpgradedInPlace()
    {
        var token = TestContext.Current.CancellationToken;
        using var database = new TestDatabase();
        await using var context = database.Context();
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("InitialSchema", token);

        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        var animal = new Domain.Livestock(1, "LV-1", LivestockType.Cattle, null);
        context.Add(animal);
        await context.SaveChangesAsync(token);
        const string boundary = """[{"latitude":0,"longitude":0},{"latitude":0,"longitude":1},{"latitude":1,"longitude":0}]""";
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO Paddocks (FarmId, Name, BoundaryJson, Version) VALUES ({farm.Id}, 'Old', {boundary}, 3)", token);
        context.Add(new PaddockAssignment(1, animal.Id, new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        await context.SaveChangesAsync(token);

        await context.Database.MigrateAsync(token);

        context.ChangeTracker.Clear();
        var paddock = await context.Paddocks.SingleAsync(token);
        Assert.Equal(("Old", boundary, 3, (DateTime?)null),
            (paddock.Name, paddock.BoundaryJson, paddock.Version, paddock.RetiredAt));
        Assert.Equal(paddock.Id, (await context.PaddockAssignments.SingleAsync(token)).PaddockId);
    }
}
