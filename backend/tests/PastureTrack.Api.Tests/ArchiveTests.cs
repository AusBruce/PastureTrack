using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Features.Assignments;
using PastureTrack.Api.Features.Dashboard;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// AC-020.1 to AC-020.5. Each test has its own database: one animal with a collar, a paddock, a
/// reading, a breach and an ended earlier assignment, its collar with a low battery alert, and a
/// second animal and collar that nothing links.
/// </summary>
public sealed class ArchiveTests : IAsyncLifetime
{
    private static readonly DateTime Start = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory = new();
    private readonly ManualTimeProvider _clock = new(Start);
    private WebApplicationFactory<Program> _host = null!;
    private HttpClient _client = null!;

    private long _animal;
    private long _other;
    private long _collar;
    private long _spare;
    private long _paddock;
    private long _assignment;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<TimeProvider>(_clock)));
        _client = _host.CreateClient();
        await using var context = Context();
        await context.Database.MigrateAsync(Token);
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);

        var animal = new Domain.Livestock(farm.Id, "LV-0001", LivestockType.Cattle, "Willow");
        var other = new Domain.Livestock(farm.Id, "LV-0002", LivestockType.Sheep);
        Device[] collars = [new(farm.Id, "COL-0001", "Red strap"), new(farm.Id, "COL-0002")];
        var paddock = new Paddock(farm.Id, "North", [new(0, 0), new(0, 1), new(1, 1)]);
        context.AddRange(animal, other, paddock);
        context.AddRange(collars);
        await context.SaveChangesAsync(Token);
        (_animal, _other, _collar, _spare, _paddock) =
            (animal.Id, other.Id, collars[0].Id, collars[1].Id, paddock.Id);

        var at = Start.AddMinutes(-1);
        var position = new GeoCoordinate(-37.001, 145.001);
        var reading = new Telemetry(_collar, _animal, position, 15, at, at);
        collars[0].RecordReading(reading);
        animal.ApplyLocation(position, at, farm.NextLiveRevision());
        var earlier = new DeviceAssignment(_collar, _animal, Start.AddDays(-30));
        earlier.End(Start.AddDays(-20));
        var current = new DeviceAssignment(_collar, _animal, Start.AddDays(-7));
        var resolved = Alert.BoundaryBreach(_animal, Start.AddDays(-9));
        resolved.Resolve(Start.AddDays(-8));
        context.AddRange(reading, earlier, current, resolved, new PaddockAssignment(_paddock, _animal, Start.AddDays(-7)),
            Alert.BoundaryBreach(_animal, at), Alert.LowBattery(_collar, at), Alert.Offline(_collar, at));
        await context.SaveChangesAsync(Token);
        _assignment = current.Id;
    }

    public ValueTask DisposeAsync()
    {
        _host.Dispose();
        _factory.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-005")]
    [Trait("Rule", "BR-012")]
    public async Task AC020_1_And_4_EndsEverythingAboutTheAnimalAtOneInstant()
    {
        var kept = await KeptAsync();
        var revision = await RevisionAsync();

        var response = await ArchiveAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Start, (await JsonAsync(response)).GetProperty("archivedAt").GetDateTime());
        await using var context = Context();
        var animal = await context.Livestock.SingleAsync(a => a.Id == _animal, Token);
        Assert.Equal((Start, revision + 1, true, 0), (animal.ArchivedAt, animal.LiveRevision, animal.LocationStale, animal.Version));
        Assert.Equal(revision + 1, await RevisionAsync());
        Assert.Equal(Start, (await context.DeviceAssignments.SingleAsync(a => a.Id == _assignment, Token)).EndedAt);
        Assert.Equal(Start, (await context.PaddockAssignments.SingleAsync(Token)).EndedAt);
        var alerts = await context.Alerts.OrderBy(a => a.Id).ToListAsync(Token);
        // The old breach keeps its time, the open one is resolved, and the collar's two stay open.
        Assert.Equal([Start.AddDays(-8), Start, null, null], alerts.Select(a => a.ResolvedAt));
        Assert.Equal(kept, await KeptAsync());
    }

    [Fact]
    public async Task AC020_2_And_3_LeavesListsAndTotalsButStaysReadable()
    {
        Assert.Equal(HttpStatusCode.OK, (await ArchiveAsync()).StatusCode);

        var list = await GetAsync<LivestockListResponse>("/api/v1/livestock");
        Assert.Equal([_other], list.Items.Select(a => a.Id));
        var dashboard = await GetAsync<DashboardResponse>("/api/v1/dashboard");
        Assert.Equal((1, 2, 0), (dashboard.TotalLivestock, dashboard.ActiveAlerts, dashboard.AlertsByType.BoundaryBreach));

        var animal = await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_animal}");
        Assert.Equal(Start, animal.ArchivedAt);
        Assert.Null(animal.Collar);
        Assert.Null(animal.Paddock);
        Assert.Empty(animal.ActiveAlerts);
        Assert.True(animal.LastLocation!.IsStale);
        var devices = await GetAsync<JsonElement>("/api/v1/devices?assignment=Unassigned");
        Assert.Equal(2, devices.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task AC020_3_TheArchivedAnimalsHistoryStaysWhenItsCollarMovesOn()
    {
        await ArchiveAsync();
        _clock.Now = Start.AddHours(1);
        var readings = await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_animal}");

        using var moved = await PostAsync(
            "/api/v1/device-assignments", $$"""{ "livestockId": {{_other}}, "deviceId": {{_collar}} }""");

        Assert.Equal(HttpStatusCode.Created, moved.StatusCode);
        var history = await GetAsync<AssignmentHistoryResponse>($"/api/v1/device-assignments?livestockId={_animal}");
        Assert.Equal(Start, history.Subject.ArchivedAt);
        Assert.Equal([Start, Start.AddDays(-20)], history.Items.Select(i => i.EndedAt));
        var collar = await GetAsync<AssignmentHistoryResponse>($"/api/v1/device-assignments?deviceId={_collar}");
        Assert.Equal([_other, _animal, _animal], collar.Items.Select(i => i.LivestockId));
        // Neither animal is given the other's position.
        Assert.Equal(readings.LastLocation,
            (await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_animal}")).LastLocation);
        Assert.Null((await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_other}")).LastLocation);
    }

    [Fact]
    public async Task AC020_RepeatingTheCommandChangesNothing()
    {
        await ArchiveAsync();
        var after = await EverythingAsync();
        _clock.Now = Start.AddDays(1);

        // Even with what was true before the animal was archived, or with nothing true at all.
        foreach (var response in new[] { await ArchiveAsync(), await SendAsync(_animal, """{ "version": 99 }""") })
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(Start, (await JsonAsync(response)).GetProperty("archivedAt").GetDateTime());
        }

        Assert.Equal(after, await EverythingAsync());
    }

    [Fact]
    [Trait("Rule", "BR-001")]
    public async Task AC020_5_AnArchivedAnimalCannotBeGivenACollarOrEditedAndKeepsItsId()
    {
        await ArchiveAsync();

        var assign = await PostAsync("/api/v1/device-assignments", $$"""{ "livestockId": {{_animal}}, "deviceId": {{_spare}} }""");
        await AssertProblemAsync(assign, HttpStatusCode.Conflict, ProblemTypes.LivestockArchived);
        var register = await PostAsync("/api/v1/livestock", """{ "identifier": "lv-0001", "type": "Cattle" }""");
        await AssertProblemAsync(register, HttpStatusCode.Conflict, ProblemTypes.DuplicateIdentifier);
        using var edit = await _client.PutAsync($"/api/v1/livestock/{_animal}",
            new StringContent("""{ "type": "Sheep", "version": 0 }""", Encoding.UTF8, "application/json"), Token);
        await AssertProblemAsync(edit, HttpStatusCode.Conflict, ProblemTypes.LivestockArchived);
    }

    [Fact]
    public async Task AnAnimalWithNothingAssignedIsArchived()
    {
        var response = await SendAsync(_other, """{ "version": 0 }""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("""{ "version": 1, "expectedAssignmentId": {a}, "expectedPaddockId": {p} }""", ProblemTypes.VersionConflict)]
    [InlineData("""{ "version": 0, "expectedPaddockId": {p} }""", ProblemTypes.AssignmentChanged)]
    [InlineData("""{ "version": 0, "expectedAssignmentId": 999, "expectedPaddockId": {p} }""", ProblemTypes.AssignmentChanged)]
    [InlineData("""{ "version": 0, "expectedAssignmentId": {a} }""", ProblemTypes.AssignmentChanged)]
    [InlineData("""{ "version": 0, "expectedAssignmentId": {a}, "expectedPaddockId": 999 }""", ProblemTypes.AssignmentChanged)]
    public async Task AConfirmationOfSomethingElseChangesNothing(string body, string type)
    {
        var before = await EverythingAsync();

        var response = await SendAsync(_animal, body
            .Replace("{a}", _assignment.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{p}", _paddock.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, type);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task InvalidAndUnknownRequestsAreRefused()
    {
        var before = await EverythingAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(_animal, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(999, """{ "version": 0 }""")).StatusCode);
        var text = await _client.PostAsync($"/api/v1/livestock/{_animal}/archive",
            new StringContent("""{ "version": 0 }""", Encoding.UTF8, "text/plain"), Token);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, text.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task AClockBehindTheHistoryIsRefused()
    {
        _clock.Now = Start.AddDays(-7);
        var before = await EverythingAsync();

        var response = await ArchiveAsync();

        await AssertProblemAsync(response, HttpStatusCode.Conflict, ProblemTypes.AssignmentTimeConflict);
        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("UPDATE ON PaddockAssignments")]
    [InlineData("UPDATE ON Alerts")]
    [InlineData("UPDATE ON Livestock")]
    public async Task AFailureAtAnyStepLeavesEverythingAsItWas(string step)
    {
        await using (var context = Context())
        {
#pragma warning disable EF1002 // The text is one of the constants above.
            await context.Database.ExecuteSqlRawAsync(
                $"CREATE TRIGGER fail_step BEFORE {step} BEGIN SELECT RAISE(ABORT, 'test failure'); END;", Token);
#pragma warning restore EF1002
        }

        var before = await EverythingAsync();

        var response = await ArchiveAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("assign")]
    [InlineData("replace")]
    [InlineData("remove")]
    [Trait("Rule", "BR-003")]
    public async Task ArchivingAgainstAnAssignmentCommandLetsExactlyOneTakeEffect(string command)
    {
        for (var round = 0; round < 8; round++)
        {
            _clock.Now = Start.AddHours(round * 2);
            var id = await NewAnimalAsync($"RACE-{round}");
            var collar = await NewCollarAsync($"RACE-C{round}");
            long? worn = null;
            if (command != "assign")
            {
                using var first = await PostAsync("/api/v1/device-assignments",
                    $$"""{ "livestockId": {{id}}, "deviceId": {{collar}} }""");
                worn = (await JsonAsync(first)).GetProperty("id").GetInt64();
                collar = await NewCollarAsync($"RACE-N{round}");
                _clock.Now = _clock.Now.AddHours(1);
            }

            var archive = $$"""{ "version": 0, "expectedAssignmentId": {{worn?.ToString(CultureInfo.InvariantCulture) ?? "null"}} }""";
            using var together = new Barrier(2);
            Func<Task<HttpResponseMessage>>[] senders =
            [
                () => SendAsync(id, archive),
                () => command switch
                {
                    "assign" => PostAsync("/api/v1/device-assignments",
                        $$"""{ "livestockId": {{id}}, "deviceId": {{collar}} }"""),
                    "replace" => PostAsync("/api/v1/device-assignments",
                        $$"""{ "livestockId": {{id}}, "deviceId": {{collar}}, "replaceExisting": true, "expectedAssignmentId": {{worn}} }"""),
                    _ => PostAsync($"/api/v1/device-assignments/{worn}/end", "{}"),
                },
            ];
            var responses = await Task.WhenAll(senders.Select(send => Task.Run(
                async () =>
                {
                    together.SignalAndWait(Token);
                    return await send();
                }, Token)));

            await using var context = Context();
            var animal = await context.Livestock.SingleAsync(a => a.Id == id, Token);
            var open = await context.DeviceAssignments.CountAsync(a => a.LivestockId == id && a.EndedAt == null, Token);
            var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
            Assert.Equal(HttpStatusCode.Conflict, Assert.Single(responses, r => r != winner).StatusCode);
            if (animal.ArchivedAt is null)
            {
                // The command went first, so the archive confirmation was out of date.
                Assert.Same(responses[1], winner);
                Assert.Equal(command == "remove" ? 0 : 1, open);
            }
            else
            {
                Assert.Same(responses[0], winner);
                Assert.Equal(0, open);
            }
        }
    }

    [Fact]
    public async Task ArchivingAgainstArchivingHappensOnce()
    {
        var revision = await RevisionAsync();

        var responses = await Task.WhenAll(ArchiveAsync(), ArchiveAsync());

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(revision + 1, await RevisionAsync());
    }

    [Fact]
    public async Task ALockedDatabaseIsReportedAndNothingIsWritten()
    {
        var before = await EverythingAsync();
        await using (var connection = new SqliteConnection($"Data Source={_factory.DatabasePath};Pooling=False"))
        {
            await connection.OpenAsync(Token);
            await using var transaction = connection.BeginTransaction(deferred: false);

            var response = await ArchiveAsync();

            await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, ProblemTypes.DatabaseBusy);
        }

        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("Production", "false")]
    [InlineData("Production", "true")]
    [InlineData("Staging", "false")]
    [InlineData("Development", "true")]
    [InlineData("Development", "")]
    [InlineData("Development", "no")]
    public async Task AReadOnlyServerHasNoArchiveRoute(string environment, string readOnly)
    {
        var before = await EverythingAsync();
        using var host = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ReadOnly:Enabled", readOnly);
        });
        using var client = host.CreateClient();

        using var response = await client.PostAsync($"/api/v1/livestock/{_animal}/archive",
            new StringContent("""{ "version": 0 }""", Encoding.UTF8, "application/json"), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    private PastureTrackDbContext Context() =>
        new(new DbContextOptionsBuilder<PastureTrackDbContext>()
            .UseSqlite($"Data Source={_factory.DatabasePath};Foreign Keys=True;Pooling=False").Options);

    private Task<HttpResponseMessage> ArchiveAsync() => SendAsync(_animal,
        $$"""{ "version": 0, "expectedAssignmentId": {{_assignment}}, "expectedPaddockId": {{_paddock}} }""");

    private Task<HttpResponseMessage> SendAsync(long id, string body) => PostAsync($"/api/v1/livestock/{id}/archive", body);

    private Task<HttpResponseMessage> PostAsync(string path, string body) =>
        _client.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"), Token);

    private async Task<T> GetAsync<T>(string path)
    {
        using var response = await _client.GetAsync(path, Token);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(Token), JsonSerializerOptions.Web)!;
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Token));

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(type, (await JsonAsync(response)).GetProperty("type").GetString());
    }

    private async Task<long> NewAnimalAsync(string identifier)
    {
        await using var context = Context();
        var farm = await context.Farms.SingleAsync(Token);
        var animal = new Domain.Livestock(farm.Id, identifier, LivestockType.Cattle);
        context.Add(animal);
        await context.SaveChangesAsync(Token);
        return animal.Id;
    }

    private async Task<long> NewCollarAsync(string identifier)
    {
        await using var context = Context();
        var farm = await context.Farms.SingleAsync(Token);
        var collar = new Device(farm.Id, identifier);
        context.Add(collar);
        await context.SaveChangesAsync(Token);
        return collar.Id;
    }

    private async Task<long> RevisionAsync()
    {
        await using var context = Context();
        return (await context.Farms.SingleAsync(Token)).LiveRevision;
    }

    /// <summary>What archiving must never touch: identity, history, readings and collars.</summary>
    private async Task<string> KeptAsync()
    {
        await using var context = Context();
        return JsonSerializer.Serialize(new
        {
            Telemetry = await context.Telemetry.AsNoTracking().ToListAsync(Token),
            Devices = await context.Devices.AsNoTracking().ToListAsync(Token),
            Starts = await context.DeviceAssignments.OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.DeviceId, a.LivestockId, a.StartedAt }).ToListAsync(Token),
            PaddockStarts = await context.PaddockAssignments.Select(a => new { a.Id, a.PaddockId, a.StartedAt }).ToListAsync(Token),
            Animals = await context.Livestock.OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.Identifier, a.Name, a.Type, a.LastLatitude, a.LastLongitude, a.LastLocationRecordedAt })
                .ToListAsync(Token),
            Alerts = await context.Alerts.OrderBy(a => a.Id).Select(a => new { a.Id, a.Type, a.RaisedAt }).ToListAsync(Token),
        });
    }

    private async Task<string> EverythingAsync()
    {
        await using var context = Context();
        return JsonSerializer.Serialize(new
        {
            Farms = await context.Farms.AsNoTracking().ToListAsync(Token),
            Livestock = await context.Livestock.AsNoTracking().OrderBy(a => a.Id).ToListAsync(Token),
            Devices = await context.Devices.AsNoTracking().OrderBy(a => a.Id).ToListAsync(Token),
            Collars = await context.DeviceAssignments.AsNoTracking().OrderBy(a => a.Id).ToListAsync(Token),
            Paddocks = await context.PaddockAssignments.AsNoTracking().OrderBy(a => a.Id).ToListAsync(Token),
            Alerts = await context.Alerts.AsNoTracking().OrderBy(a => a.Id).ToListAsync(Token),
        });
    }
}
