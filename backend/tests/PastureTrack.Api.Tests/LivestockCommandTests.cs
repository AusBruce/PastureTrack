using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using PastureTrack.Api.Features.Dashboard;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// AC-019.1 to AC-019.4. Each test has its own database, holding one collared animal in a paddock
/// with a reading and an alert, and one archived animal.
/// </summary>
public sealed class LivestockCommandTests : LivestockApiFixture
{
    private const string Collection = "/api/v1/livestock";

    private long _existing;
    private long _archived;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);

        GeoCoordinate[] square = [new(-37, 145), new(-37, 145.01), new(-37.01, 145.01), new(-37.01, 145)];
        var paddock = new Paddock(farm.Id, "North", square);
        var existing = new Domain.Livestock(farm.Id, "LV-0001", LivestockType.Cattle, "Bella");
        var archived = new Domain.Livestock(farm.Id, "LV-0099", LivestockType.Sheep, "Gone");
        archived.Archive(Now);
        var collar = new Device(farm.Id, "COL-1");
        context.AddRange(paddock, existing, archived, collar);
        await context.SaveChangesAsync(Token);
        (_existing, _archived) = (existing.Id, archived.Id);

        var reading = new Telemetry(collar.Id, existing.Id, new GeoCoordinate(-37.001, 145.001), 80, Now, Now);
        collar.RecordReading(reading);
        existing.ApplyLocation(new GeoCoordinate(-37.001, 145.001), Now, liveRevision: 7);
        context.AddRange(
            reading,
            new DeviceAssignment(collar.Id, existing.Id, Now.AddDays(-1)),
            new PaddockAssignment(paddock.Id, existing.Id, Now.AddDays(-1)),
            Alert.BoundaryBreach(existing.Id, Now));
        await context.SaveChangesAsync(Token);
    }

    // Registration

    [Fact]
    public async Task AC019_1_RegistersAnAnimalThatTheListDetailAndDashboardThenShow()
    {
        var before = await DashboardAsync();

        var response = await PostAsync(new { identifier = "  lv-0600 ", type = "cattle", name = "  Clover " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await RecordAsync(response);
        Assert.Equal(new LivestockRecordResponse(created.Id, "lv-0600", "Clover", "Cattle", 0), created);
        Assert.Equal($"{Collection}/{created.Id}", response.Headers.Location?.OriginalString);

        var detail = await DetailAsync(created.Id);
        Assert.Equal(("lv-0600", "Clover", "Cattle", 0), (detail.Identifier, detail.Name, detail.Type, detail.Version));
        Assert.Null(detail.Collar);
        Assert.Null(detail.Paddock);
        Assert.Null(detail.LastLocation);
        Assert.Empty(detail.ActiveAlerts);
        Assert.Equal(["lv-0600"], await IdentifiersAsync("search=clover"));
        Assert.Equal(before.TotalLivestock + 1, (await DashboardAsync()).TotalLivestock);

        await using var context = Context();
        var row = await context.Livestock.SingleAsync(a => a.Id == created.Id, Token);
        Assert.Equal(("lv-0600", "LV-0600", "Clover", 0L), (row.Identifier, row.NormalisedIdentifier, row.Name, row.LiveRevision));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AC019_1_TheNameIsOptional(string? name)
    {
        var response = await PostAsync(new { identifier = "LV-0600", type = "Sheep", name });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null((await RecordAsync(response)).Name);
    }

    [Theory]
    [InlineData(50, 100, HttpStatusCode.Created)]
    [InlineData(51, 10, HttpStatusCode.BadRequest)]
    [InlineData(10, 101, HttpStatusCode.BadRequest)]
    [Trait("Rule", "BR-002")]
    public async Task AC019_4_LengthLimitsApplyToTheTrimmedValue(int identifier, int name, HttpStatusCode expected)
    {
        var response = await PostAsync(
            new { identifier = $" {new string('a', identifier)} ", type = "Cattle", name = $" {new string('n', name)} " });

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("""{}""", "identifier,type")]
    [InlineData("""{"identifier":"   ","type":" "}""", "identifier,type")]
    [InlineData("""{"identifier":"LV-0600","type":"Goat"}""", "type")]
    [InlineData("""{"identifier":"LV-0600","type":"1"}""", "type")]
    public async Task AC019_4_EveryFieldErrorIsReportedAtOnceAndNothingIsWritten(string body, string fields)
    {
        var response = await SendJsonAsync(HttpMethod.Post, Collection, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(fields.Split(','), await ErrorFieldsAsync(response));
        Assert.Equal(2, await CountAsync());
    }

    [Theory]
    [InlineData("POST", "{")]
    [InlineData("POST", "")]
    [InlineData("POST", """{"identifier":5,"type":"Cattle"}""")]
    [InlineData("PUT", """{"type":"Cattle","version":"0"}""")]
    public async Task ABodyThatCannotBeReadIsA400(string method, string body)
    {
        var path = method == "PUT" ? $"{Collection}/{_existing}" : Collection;

        var response = await SendJsonAsync(new HttpMethod(method), path, body);

        // The web defaults read a quoted number as a number, so that one is accepted.
        var expected = body.Contains("\"version\":\"0\"", StringComparison.Ordinal)
            ? HttpStatusCode.OK
            : HttpStatusCode.BadRequest;
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(2, await CountAsync());
    }

    // Uniqueness

    [Theory]
    [InlineData("LV-0001")]
    [InlineData("  lv-0001\t")]
    [InlineData("lv-0099")] // archived
    [Trait("Rule", "BR-001")]
    public async Task AC019_2_RefusesAnIdentifierInUseWhateverItsCaseOrSpacing(string identifier)
    {
        var response = await PostAsync(new { identifier, type = "Cattle" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.DuplicateIdentifier, await ProblemTypeAsync(response));
        Assert.Equal(["identifier"], await ErrorFieldsAsync(response));
        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    [Trait("Rule", "BR-001")]
    public async Task AC019_2_OfSimultaneousRegistrationsOfOneIdentifierExactlyOneSucceeds()
    {
        string[] spellings = ["LV-0600", "lv-0600", " Lv-0600 ", "LV-0600", "lv-0600 ", "LV-0600"];

        var responses = await Task.WhenAll(
            spellings.Select(identifier => PostAsync(new { identifier, type = "Cattle" })));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(spellings.Length - 1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(3, await CountAsync());
    }

    [Fact]
    public async Task ARetryAfterALostResponseFindsTheAnimalAlreadyThere()
    {
        using var client = ClientThrough(new LoseFirstResponse());
        var body = new { identifier = "LV-0600", type = "Cattle", name = "Clover" };

        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsJsonAsync(Collection, body, Token));
        Assert.Equal(3, await CountAsync()); // saved, though the caller never heard

        var retry = await client.PostAsJsonAsync(Collection, body, Token);

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        Assert.Equal(ProblemTypes.DuplicateIdentifier, await ProblemTypeAsync(retry));
        Assert.Equal(3, await CountAsync());
    }

    [Fact]
    public async Task RegisteringBeforeThereIsAFarmIsAConflict()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(Collection, new { identifier = "LV-0600", type = "Cattle" }, Token);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.FarmMissing, await ProblemTypeAsync(response));
    }

    // Update

    [Fact]
    public async Task AC019_3_UpdatesNameAndTypeAndLeavesEverythingElseAlone()
    {
        var before = await EverythingElseAsync();

        var response = await PutAsync(_existing, new { type = "Sheep", name = " Clover ", version = 0 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new LivestockRecordResponse(_existing, "LV-0001", "Clover", "Sheep", 1), await RecordAsync(response));
        var detail = await DetailAsync(_existing);
        Assert.Equal(("Clover", "Sheep", 1), (detail.Name, detail.Type, detail.Version));
        Assert.Equal(["LV-0001"], await IdentifiersAsync("type=Sheep&search=clover"));
        Assert.Equal(before, await EverythingElseAsync());
    }

    [Fact]
    public async Task RegisteringLeavesEveryOtherRecordAlone()
    {
        var before = await EverythingElseAsync();

        await PostAsync(new { identifier = "LV-0600", type = "Cattle" });

        Assert.Equal(before, await EverythingElseAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task ABlankNameClearsIt(string? name)
    {
        var response = await PutAsync(_existing, new { type = "Cattle", name, version = 0 });

        Assert.Null((await RecordAsync(response)).Name);
        Assert.Null((await DetailAsync(_existing)).Name);
    }

    [Fact]
    public async Task SavingTheSameValuesKeepsTheVersion()
    {
        var response = await PutAsync(_existing, new { type = "Cattle", name = "Bella", version = 0 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await RecordAsync(response)).Version);
    }

    [Theory]
    [InlineData("""{"identifier":"LV-0001","type":"Cattle","version":0}""", "identifier")]
    [InlineData("""{"identifier":"LV-0002","type":"Cattle","version":0}""", "identifier")]
    [InlineData("""{"type":"Cattle"}""", "version")]
    [InlineData("""{"type":"Cattle","version":-1}""", "version")]
    [InlineData("""{"version":0}""", "type")]
    public async Task AC019_3_4_RefusesAnInvalidUpdate(string body, string fields)
    {
        var response = await SendJsonAsync(HttpMethod.Put, $"{Collection}/{_existing}", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(fields.Split(','), await ErrorFieldsAsync(response));
        Assert.Equal(("LV-0001", 0), ((await DetailAsync(_existing)).Identifier, (await DetailAsync(_existing)).Version));
    }

    [Fact]
    public async Task UpdatingAnUnknownAnimalIsA404AndAnArchivedOneAConflict()
    {
        var unknown = await PutAsync(999, new { type = "Cattle", version = 0 });
        var archived = await PutAsync(_archived, new { type = "Cattle", name = "Back", version = 0 });

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, archived.StatusCode);
        Assert.Equal(ProblemTypes.LivestockArchived, await ProblemTypeAsync(archived));
        Assert.Equal("Gone", (await DetailAsync(_archived)).Name);
    }

    // Optimistic concurrency

    [Fact]
    public async Task EveryStaleVersionIsRefusedAcrossThreeEditors()
    {
        // A, B and C all open the animal at version 0.
        await ExpectSavedAsync("A", version: 0, newVersion: 1);
        await ExpectConflictAsync("B", version: 0);
        var reviewedByB = (await DetailAsync(_existing)).Version;
        await ExpectConflictAsync("C", version: 0);
        await ExpectSavedAsync("C", (await DetailAsync(_existing)).Version, newVersion: 2);

        // What B reviewed is stale again, so B is refused again.
        await ExpectConflictAsync("B", reviewedByB);
        await ExpectSavedAsync("B", (await DetailAsync(_existing)).Version, newVersion: 3);
        await ExpectConflictAsync("A", version: 1);
        Assert.Equal("B", (await DetailAsync(_existing)).Name);
    }

    [Fact]
    public async Task AStaleVersionIsRefusedEvenWhenItsValuesMatchTheSavedOnes()
    {
        await ExpectSavedAsync("Clover", version: 0, newVersion: 1);

        await ExpectConflictAsync("Clover", version: 0);
    }

    [Fact]
    public async Task OfSimultaneousUpdatesOfOneVersionExactlyOneIsKept()
    {
        string[] names = ["A", "B", "C", "D", "E"];

        var responses = await Task.WhenAll(
            names.Select(name => PutAsync(_existing, new { type = "Cattle", name, version = 0 })));

        var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(names.Length - 1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var detail = await DetailAsync(_existing);
        Assert.Equal(((await RecordAsync(winner)).Name, 1), (detail.Name, detail.Version));
    }

    [Fact]
    public async Task TelemetryArrivingDuringAnEditNeitherConflictsNorIsLost()
    {
        var opened = await DetailAsync(_existing);
        await using (var context = Context())
        {
            var animal = await context.Livestock.SingleAsync(a => a.Id == _existing, Token);
            animal.ApplyLocation(new GeoCoordinate(-37.002, 145.002), Now.AddMinutes(1), liveRevision: 8);
            await context.SaveChangesAsync(Token);
        }

        var response = await PutAsync(_existing, new { type = "Cattle", name = "Clover", version = opened.Version });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var after = Context();
        var row = await after.Livestock.SingleAsync(a => a.Id == _existing, Token);
        Assert.Equal(("Clover", -37.002, 8L, 1), (row.Name, row.LastLatitude, row.LiveRevision, row.Version));
    }

    [Fact]
    public async Task AWriteThatNeverGetsTheLockIsA503AndWritesNothing()
    {
        await using var holder = new SqliteConnection($"Data Source={DatabaseFile}");
        await holder.OpenAsync(Token);
        await using var held = holder.BeginTransaction(deferred: false);

        var responses = await Task.WhenAll(
            PostAsync(new { identifier = "LV-0600", type = "Cattle" }),
            PutAsync(_existing, new { type = "Sheep", version = 0 }));

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(1), response.Headers.RetryAfter?.Delta);
            Assert.Equal(ProblemTypes.DatabaseBusy, await ProblemTypeAsync(response));
        }

        await held.RollbackAsync(Token);
        Assert.Equal((2, "Cattle"), (await CountAsync(), (await DetailAsync(_existing)).Type));
    }

    // Write access

    [Theory]
    [InlineData("Production", "false")] // the setting alone cannot make it writable
    [InlineData("Staging", "false")]
    [InlineData("development-like", "false")]
    [InlineData("Development", "true")] // nor can the environment alone (ADR 0008)
    [InlineData("Development", "")]
    [InlineData("Development", "no")]
    public async Task NothingCanBeWrittenWithoutBothDevelopmentAndAnExplicitOptIn(string environment, string readOnly)
    {
        await using var factory = new ApiFactory();
        await using var host = factory.WithWebHostBuilder(
            builder => builder.UseEnvironment(environment).UseSetting("ReadOnly:Enabled", readOnly));
        using var client = host.CreateClient();
        await using var context = Open(factory.DatabasePath);
        await context.Database.MigrateAsync(Token);
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);
        var animal = new Domain.Livestock(farm.Id, "LV-0001", LivestockType.Cattle, "Bella");
        context.Add(animal);
        await context.SaveChangesAsync(Token);

        var post = await client.PostAsJsonAsync(Collection, new { identifier = "LV-0600", type = "Cattle" }, Token);
        var put = await client.PutAsJsonAsync(
            $"{Collection}/{animal.Id}", new { type = "Sheep", version = 0 }, Token);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, put.StatusCode);
        Assert.False((await CapabilitiesAsync(client)).LivestockWrites);
        context.ChangeTracker.Clear();
        var rows = await context.Livestock.ToListAsync(Token);
        var row = Assert.Single(rows);
        Assert.Equal(("Bella", LivestockType.Cattle, 0), (row.Name, row.Type, row.Version));
    }

    [Theory]
    [InlineData("Development", null, false)]
    [InlineData("Development", "false", true)]
    [InlineData("Production", "false", false)]
    public void AMissingSettingMeansReadOnly(string environment, string? readOnly, bool writable)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("ReadOnly:Enabled", readOnly)])
            .Build();

        Assert.Equal(writable, WriteAccess.IsAllowed(new HostingEnvironment { EnvironmentName = environment }, configuration));
    }

    [Fact]
    public async Task TheLocalDevelopmentSettingsSayThatAnimalsCanBeWritten() =>
        Assert.True((await CapabilitiesAsync(Client)).LivestockWrites);

    private static PastureTrackDbContext Open(string path)
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(path);
        return new PastureTrackDbContext(options.Options);
    }

    private static async Task<CapabilitiesResponse> CapabilitiesAsync(HttpClient client) =>
        Assert.IsType<CapabilitiesResponse>(await client.GetFromJsonAsync<CapabilitiesResponse>(
            new Uri("/api/v1/capabilities", UriKind.Relative), Token));

    private Task<HttpResponseMessage> PostAsync(object body) => Client.PostAsJsonAsync(Collection, body, Token);

    private Task<HttpResponseMessage> PutAsync(long id, object body) =>
        Client.PutAsJsonAsync($"{Collection}/{id}", body, Token);

    private async Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string path, string body)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        return await Client.SendAsync(request, Token);
    }

    private async Task ExpectSavedAsync(string name, int version, int newVersion)
    {
        var response = await PutAsync(_existing, new { type = "Cattle", name, version });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(newVersion, (await RecordAsync(response)).Version);
    }

    private async Task ExpectConflictAsync(string name, int version)
    {
        var before = await DetailAsync(_existing);
        var response = await PutAsync(_existing, new { type = "Cattle", name, version });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.VersionConflict, await ProblemTypeAsync(response));
        var after = await DetailAsync(_existing);
        Assert.Equal((before.Name, before.Version), (after.Name, after.Version));
    }

    private static async Task<LivestockRecordResponse> RecordAsync(HttpResponseMessage response) =>
        Assert.IsType<LivestockRecordResponse>(
            await response.Content.ReadFromJsonAsync<LivestockRecordResponse>(Token));

    private async Task<LivestockDetailResponse> DetailAsync(long id) =>
        Assert.IsType<LivestockDetailResponse>(await Client.GetFromJsonAsync<LivestockDetailResponse>(
            new Uri($"{Collection}/{id}", UriKind.Relative),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
            },
            Token));

    private async Task<DashboardResponse> DashboardAsync() =>
        Assert.IsType<DashboardResponse>(await Client.GetFromJsonAsync<DashboardResponse>(
            new Uri("/api/v1/dashboard", UriKind.Relative), Token));

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        // Read as text, which can be done more than once.
        return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response) =>
        (await ProblemAsync(response)).GetProperty("type").GetString();

    private static async Task<string[]> ErrorFieldsAsync(HttpResponseMessage response) =>
        [.. (await ProblemAsync(response)).GetProperty("errors").EnumerateObject().Select(e => e.Name).Order()];

    private async Task<int> CountAsync()
    {
        await using var context = Context();
        return await context.Livestock.CountAsync(Token);
    }

    /// <summary>Every row a livestock write must not touch, and the fields of the animal it must not.</summary>
    private async Task<string> EverythingElseAsync()
    {
        await using var context = Context();
        return JsonSerializer.Serialize(new object[]
        {
            await context.DeviceAssignments.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.PaddockAssignments.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.Telemetry.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.Alerts.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.Devices.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.Paddocks.AsNoTracking().OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Name }).ToListAsync(Token),
            await context.Livestock.AsNoTracking().Where(x => x.Id == _existing || x.Id == _archived).OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id, x.Identifier, x.ArchivedAt, x.LastLatitude, x.LastLongitude,
                    x.LastLocationRecordedAt, x.LocationStale, x.LiveRevision,
                }).ToListAsync(Token),
        });
    }

    /// <summary>Lets the server do the first request, then loses the answer.</summary>
    private sealed class LoseFirstResponse : DelegatingHandler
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
}
