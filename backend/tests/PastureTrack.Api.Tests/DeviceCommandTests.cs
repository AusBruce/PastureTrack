using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Features.Dashboard;
using PastureTrack.Api.Features.Devices;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// AC-021.1 to AC-021.5. Each test has its own database, holding a worn collar with a reading, a past
/// wearer and an alert, and a second collar that has never reported.
/// </summary>
public sealed class DeviceCommandTests : LivestockApiFixture
{
    private const string Collection = "/api/v1/devices";

    /// <summary>Everything that telemetry, assignment or the server owns, under every name in use.</summary>
    private const string Prohibited = """
        "id": 77, "farmId": 9, "normalisedIdentifier": "X", "batteryPercent": 55, "lastBatteryPercent": 55,
        "isLowBattery": true, "connectivity": "Online", "lastReceivedAt": "2030-03-01T12:00:00Z",
        "lastRecordedAt": "2030-03-01T12:00:00Z", "lastLatitude": 1, "lastLongitude": 2,
        "lastLocation": { "latitude": 1, "longitude": 2, "recordedAt": "2030-03-01T12:00:00Z", "freshness": "Unknown" },
        "livestock": { "id": 1 }, "livestockId": 1, "assignedAt": "2030-03-01T12:00:00Z", "endedAt": "2030-03-01T12:00:00Z",
        "telemetry": [{ "batteryPercent": 55 }], "alerts": [], "liveRevision": 99
        """;

    private long _existing;
    private long _other;
    private long _animal;
    private long _spareAnimal;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);

        var existing = new Device(farm.Id, "COL-0001", "Spare");
        var other = new Device(farm.Id, "COL-0002");
        var animal = new Domain.Livestock(farm.Id, "LV-0001", LivestockType.Cattle, "Bella");
        var spare = new Domain.Livestock(farm.Id, "LV-0002", LivestockType.Cattle);
        context.AddRange(existing, other, animal, spare);
        await context.SaveChangesAsync(Token);
        (_existing, _other, _animal, _spareAnimal) = (existing.Id, other.Id, animal.Id, spare.Id);

        var position = new GeoCoordinate(-37.001, 145.001);
        var reading = new Telemetry(existing.Id, animal.Id, position, 15, Now, Now);
        existing.RecordReading(reading);
        animal.ApplyLocation(position, Now, liveRevision: 7);
        var past = new DeviceAssignment(existing.Id, spare.Id, Now.AddDays(-3));
        past.End(Now.AddDays(-2));
        context.AddRange(
            reading,
            past,
            new DeviceAssignment(existing.Id, animal.Id, Now.AddDays(-1)),
            Alert.LowBattery(existing.Id, Now));
        await context.SaveChangesAsync(Token);
    }

    // Registration

    [Fact]
    [Trait("Rule", "BR-006")]
    [Trait("Rule", "BR-007")]
    public async Task AC021_1_RegistersACollarThatAwaitsItsFirstSignalEverywhere()
    {
        var before = (await DashboardAsync()).DeviceHealth;

        var response = await PostAsync(new { identifier = "  col-2001 ", label = "  Red strap " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await RecordAsync(response);
        Assert.Equal(new DeviceRecordResponse(created.Id, "col-2001", "Red strap", 0), created);
        Assert.Equal($"{Collection}/{created.Id}", response.Headers.Location?.OriginalString);

        Assert.Equal(
            new DeviceDetailResponse(created.Id, "col-2001", "Red strap", 0, null, null, false,
                "AwaitingFirstSignal", null, null, "Australia/Melbourne", null),
            await DetailAsync(created.Id));
        var listed = Assert.Single((await ListAsync()).Items, i => i.Id == created.Id);
        Assert.Equal(
            new DeviceListItem(created.Id, "col-2001", "Red strap", null, null, false, "AwaitingFirstSignal", null), listed);

        // Only the total and the collars awaiting a signal grow.
        Assert.Equal(
            before with
            {
                TotalDevices = before.TotalDevices + 1,
                AwaitingFirstSignal = before.AwaitingFirstSignal + 1,
            },
            (await DashboardAsync()).DeviceHealth);

        await using var context = Context();
        var row = await context.Devices.SingleAsync(d => d.Id == created.Id, Token);
        Assert.Equal(("col-2001", "COL-2001", "Red strap", 0),
            (row.DeviceIdentifier, row.NormalisedIdentifier, row.Label, row.Version));
        Assert.Null(row.LastBatteryPercent);
        Assert.Null(row.LastLatitude);
        Assert.Null(row.LastLongitude);
        Assert.Null(row.LastRecordedAt);
        Assert.Null(row.LastReceivedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AC021_1_TheLabelIsOptional(string? label)
    {
        var response = await PostAsync(new { identifier = "COL-2001", label });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null((await RecordAsync(response)).Label);
    }

    [Fact]
    public async Task CollarsMayShareALabel()
    {
        var response = await PostAsync(new { identifier = "COL-2001", label = "Spare" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, (await ListAsync()).Items.Count(i => i.Label == "Spare"));
    }

    [Theory]
    [InlineData(50, 100, HttpStatusCode.Created)]
    [InlineData(51, 10, HttpStatusCode.BadRequest)]
    [InlineData(10, 101, HttpStatusCode.BadRequest)]
    [Trait("Rule", "BR-002")]
    public async Task AC021_5_LengthLimitsApplyToTheTrimmedValue(int identifier, int label, HttpStatusCode expected)
    {
        var response = await PostAsync(
            new { identifier = $" {new string('a', identifier)} ", label = $" {new string('n', label)} " });

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task AC021_5_EveryFieldErrorIsReportedAtOnceAndNothingIsWritten()
    {
        var response = await PostAsync(new { identifier = "  ", label = new string('n', 101) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["identifier", "label"], await ErrorFieldsAsync(response));
        Assert.Equal(2, await CountAsync());
    }

    [Theory]
    [InlineData("POST", "{")]
    [InlineData("POST", "")]
    [InlineData("POST", """{"identifier":5}""")]
    [InlineData("PUT", """{"label":5,"version":0}""")]
    [InlineData("PUT", """{"label":"X","version":"many"}""")]
    public async Task AC021_5_ABodyThatCannotBeReadIsA400(string method, string body)
    {
        var response = await SendJsonAsync(
            new HttpMethod(method), method == "PUT" ? $"{Collection}/{_existing}" : Collection, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal((2, "Spare"), (await CountAsync(), (await DetailAsync(_existing)).Label));
    }

    [Fact]
    public async Task RegisteringBeforeThereIsAFarmIsAConflict()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(Collection, new { identifier = "COL-2001" }, Token);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.FarmMissing, await ProblemTypeAsync(response));
    }

    // Uniqueness

    [Theory]
    [InlineData("COL-0001")]
    [InlineData("  col-0001\t")]
    [Trait("Rule", "BR-002")]
    public async Task AC021_2_RefusesAnIdentifierInUseAndSaysWhichCollarHasIt(string identifier)
    {
        var response = await PostAsync(new { identifier });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.DuplicateIdentifier, await ProblemTypeAsync(response));
        Assert.Equal(["identifier"], await ErrorFieldsAsync(response));
        Assert.Equal(_existing, (await ProblemAsync(response)).GetProperty("existingDeviceId").GetInt64());
        Assert.Equal((2, "Spare"), (await CountAsync(), (await DetailAsync(_existing)).Label));
    }

    [Fact]
    [Trait("Rule", "BR-002")]
    public async Task AC021_2_OfSimultaneousRegistrationsOfOneIdentifierExactlyOneSucceeds()
    {
        string[] spellings = ["COL-2001", "col-2001", " Col-2001 ", "COL-2001", "col-2001 ", "COL-2001"];

        var responses = await Task.WhenAll(spellings.Select(identifier => PostAsync(new { identifier })));

        var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var id = (await RecordAsync(winner)).Id;
        var losers = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(spellings.Length - 1, losers.Count);
        foreach (var loser in losers)
        {
            Assert.Equal(id, (await ProblemAsync(loser)).GetProperty("existingDeviceId").GetInt64());
        }

        Assert.Equal(3, await CountAsync());
    }

    [Fact]
    public async Task ARetryAfterALostResponseIsLedToTheCollarThatWasSaved()
    {
        using var client = ClientThrough(new LoseFirstResponse());
        var body = new { identifier = "COL-2001", label = "Red strap" };

        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsJsonAsync(Collection, body, Token));
        var retry = await client.PostAsJsonAsync(Collection, body, Token);

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        var saved = await DetailAsync((await ProblemAsync(retry)).GetProperty("existingDeviceId").GetInt64());
        Assert.Equal(("COL-2001", "Red strap"), (saved.Identifier, saved.Label));
        Assert.Equal(3, await CountAsync());
    }

    // Update

    [Fact]
    public async Task AC021_3_UpdatesTheLabelInTheListAndDetailAndLeavesEverythingElseAlone()
    {
        var before = await EverythingElseAsync();
        var health = await DashboardAsync();

        var response = await PutAsync(_existing, new { label = "  North mob ", version = 0 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new DeviceRecordResponse(_existing, "COL-0001", "North mob", 1), await RecordAsync(response));
        var detail = await DetailAsync(_existing);
        Assert.Equal(("North mob", 1), (detail.Label, detail.Version));
        Assert.Equal("North mob", (await ListAsync()).Items.Single(i => i.Id == _existing).Label);
        Assert.Equal(before, await EverythingElseAsync());
        Assert.Equal(health, await DashboardAsync());
    }

    [Theory]
    [InlineData("""{"label":null,"version":0}""")]
    [InlineData("""{"label":"  ","version":0}""")]
    [InlineData("""{"version":0}""")]
    public async Task AC021_3_ABlankOrMissingLabelClearsIt(string body)
    {
        var response = await SendJsonAsync(HttpMethod.Put, $"{Collection}/{_existing}", body);

        Assert.Equal(new DeviceRecordResponse(_existing, "COL-0001", null, 1), await RecordAsync(response));
        Assert.Null((await DetailAsync(_existing)).Label);
    }

    [Fact]
    public async Task SavingTheSameLabelKeepsTheVersion()
    {
        var response = await PutAsync(_existing, new { label = " Spare ", version = 0 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await RecordAsync(response)).Version);
    }

    [Theory]
    [InlineData("""{"identifier":"COL-0001","label":"X","version":0}""", "identifier")]
    [InlineData("""{"identifier":"COL-0003","label":"X","version":0}""", "identifier")]
    [InlineData("""{"label":"X"}""", "version")]
    [InlineData("""{"identifier":"","label":"X","version":-1}""", "identifier,version")]
    public async Task AC021_3_RefusesAnIdentifierOrAMissingVersion(string body, string fields)
    {
        var response = await SendJsonAsync(HttpMethod.Put, $"{Collection}/{_existing}", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(fields.Split(','), await ErrorFieldsAsync(response));
        var detail = await DetailAsync(_existing);
        Assert.Equal(("COL-0001", "Spare", 0), (detail.Identifier, detail.Label, detail.Version));
    }

    [Theory]
    [InlineData(100, HttpStatusCode.OK)]
    [InlineData(101, HttpStatusCode.BadRequest)]
    public async Task AC021_5_TheLabelLimitAppliesToAnUpdate(int length, HttpStatusCode expected)
    {
        var response = await PutAsync(_existing, new { label = $" {new string('n', length)} ", version = 0 });

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.OK ? 1 : 0, (await DetailAsync(_existing)).Version);
    }

    [Fact]
    public async Task UpdatingAnUnknownCollarIsA404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(999, new { label = "X", version = 0 })).StatusCode);

    // Ownership

    [Fact]
    public async Task AC021_4_TelemetryAndAssignmentSentWithARegistrationAreNotStored()
    {
        var before = await EverythingElseAsync();

        var response = await SendJsonAsync(HttpMethod.Post, Collection,
            $$"""{ "identifier": "COL-2001", "label": "X", "version": 5, {{Prohibited}} }""");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await RecordAsync(response)).Id;
        Assert.NotEqual(77, id);
        Assert.Equal(before, await EverythingElseAsync());
        Assert.Equal(
            new DeviceDetailResponse(id, "COL-2001", "X", 0, null, null, false, "AwaitingFirstSignal", null, null,
                "Australia/Melbourne", null),
            await DetailAsync(id));
    }

    [Fact]
    public async Task AC021_4_TelemetryAndAssignmentSentWithAnUpdateChangeNothing()
    {
        var before = await EverythingElseAsync();

        foreach (var (id, version) in new[] { (_existing, 0), (_other, 0) })
        {
            var response = await SendJsonAsync(HttpMethod.Put, $"{Collection}/{id}",
                $$"""{ "label": "X", "version": {{version}}, {{Prohibited}} }""");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(before, await EverythingElseAsync());
        Assert.Equal("AwaitingFirstSignal", (await DetailAsync(_other)).Connectivity);
    }

    // Concurrency

    [Fact]
    public async Task EveryStaleVersionIsRefusedAcrossThreeEditors()
    {
        // A, B and C all open the collar at version 0.
        await ExpectSavedAsync("A", version: 0, newVersion: 1);
        await ExpectConflictAsync("B", version: 0);
        var reviewedByB = (await DetailAsync(_existing)).Version;
        await ExpectConflictAsync("C", version: 0);
        await ExpectSavedAsync("C", (await DetailAsync(_existing)).Version, newVersion: 2);

        // What B reviewed is stale again, so B is refused again.
        await ExpectConflictAsync("B", reviewedByB);
        await ExpectSavedAsync("B", (await DetailAsync(_existing)).Version, newVersion: 3);
        await ExpectConflictAsync("A", version: 1);
        Assert.Equal("B", (await DetailAsync(_existing)).Label);
    }

    [Fact]
    public async Task AStaleVersionIsRefusedEvenWhenItsLabelMatchesTheSavedOne()
    {
        await ExpectSavedAsync("North mob", version: 0, newVersion: 1);

        await ExpectConflictAsync("North mob", version: 0);
    }

    [Fact]
    public async Task OfSimultaneousUpdatesOfOneVersionExactlyOneIsKept()
    {
        string[] labels = ["A", "B", "C", "D", "E"];

        var responses = await Task.WhenAll(labels.Select(label => PutAsync(_existing, new { label, version = 0 })));

        var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(labels.Length - 1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var detail = await DetailAsync(_existing);
        Assert.Equal(((await RecordAsync(winner)).Label, 1), (detail.Label, detail.Version));
    }

    [Fact]
    public async Task AReadingStoredWhileTheFormIsOpenNeitherConflictsNorIsLost()
    {
        var opened = await DetailAsync(_existing);
        await using (var context = Context())
        {
            await StoreReadingAsync(context);
        }

        var response = await PutAsync(_existing, new { label = "North mob", version = opened.Version });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertBothKeptAsync();
    }

    [Fact]
    public async Task AReadingBeingStoredWhileTheUpdateWaitsIsNotLost()
    {
        await using var context = Context();
        await using var ingestion = await context.Database.BeginTransactionAsync(Token); // takes the lock
        var update = Task.Run(() => PutAsync(_existing, new { label = "North mob", version = 0 }), Token);
        await Task.Delay(300, Token);
        Assert.False(update.IsCompleted);

        await StoreReadingAsync(context);
        await ingestion.CommitAsync(Token);

        Assert.Equal(HttpStatusCode.OK, (await update).StatusCode);
        await AssertBothKeptAsync();
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task AChangeOfWearerAroundAnUpdateNeitherConflictsNorIsLost()
    {
        var opened = await DetailAsync(_existing);
        await using (var context = Context())
        {
            var worn = await context.DeviceAssignments.SingleAsync(a => a.DeviceId == _existing && a.EndedAt == null, Token);
            worn.End(Now);
            await context.SaveChangesAsync(Token);
            context.Add(new DeviceAssignment(_existing, _spareAnimal, Now));
            await context.SaveChangesAsync(Token);
        }

        var response = await PutAsync(_existing, new { label = "North mob", version = opened.Version });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((_animal, _spareAnimal), (opened.Livestock!.Id, (await DetailAsync(_existing)).Livestock!.Id));
        await using var after = Context();
        Assert.Equal(3, await after.DeviceAssignments.CountAsync(a => a.DeviceId == _existing, Token));
    }

    [Fact]
    public async Task AWriteThatNeverGetsTheLockIsA503AndWritesNothing()
    {
        await using var holder = new SqliteConnection($"Data Source={DatabaseFile}");
        await holder.OpenAsync(Token);
        await using var held = holder.BeginTransaction(deferred: false);

        var responses = await Task.WhenAll(
            PostAsync(new { identifier = "COL-2001" }),
            PutAsync(_existing, new { label = "X", version = 0 }));

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(1), response.Headers.RetryAfter?.Delta);
            Assert.Equal(ProblemTypes.DatabaseBusy, await ProblemTypeAsync(response));
        }

        await held.RollbackAsync(Token);
        Assert.Equal((2, "Spare"), (await CountAsync(), (await DetailAsync(_existing)).Label));
    }

    // Write access

    [Theory]
    [InlineData("Production", "false")] // the setting alone cannot make it writable
    [InlineData("Staging", "false")]
    [InlineData("Development", "true")] // nor can the environment alone (ADR 0008)
    [InlineData("Development", "")]
    public async Task NothingCanBeWrittenWithoutBothDevelopmentAndAnExplicitOptIn(string environment, string readOnly)
    {
        await using var factory = new ApiFactory();
        await using var host = factory.WithWebHostBuilder(
            builder => builder.UseEnvironment(environment).UseSetting("ReadOnly:Enabled", readOnly));
        using var client = host.CreateClient();
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(factory.DatabasePath);
        await using var context = new PastureTrackDbContext(options.Options);
        await context.Database.MigrateAsync(Token);
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);
        var device = new Device(farm.Id, "COL-0001", "Spare");
        context.Add(device);
        await context.SaveChangesAsync(Token);

        var post = await client.PostAsJsonAsync(Collection, new { identifier = "COL-2001" }, Token);
        var put = await client.PutAsJsonAsync($"{Collection}/{device.Id}", new { label = "X", version = 0 }, Token);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, put.StatusCode);
        Assert.False(await DeviceWritesAsync(client));
        context.ChangeTracker.Clear();
        var row = Assert.Single(await context.Devices.ToListAsync(Token));
        Assert.Equal(("Spare", 0), (row.Label, row.Version));
    }

    [Fact]
    public async Task TheLocalDevelopmentSettingsSayThatDevicesCanBeWritten() =>
        Assert.True(await DeviceWritesAsync(Client));

    private static async Task<bool> DeviceWritesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>(new Uri("/api/v1/capabilities", UriKind.Relative), Token))
            .GetProperty("deviceWrites").GetBoolean();

    /// <summary>Stores a newer reading as ingestion will: the history, the collar and the wearer together.</summary>
    private async Task StoreReadingAsync(PastureTrackDbContext context)
    {
        var at = Now.AddMinutes(1);
        var position = new GeoCoordinate(-37.002, 145.002);
        var reading = new Telemetry(_existing, _animal, position, 14, at, at);
        (await context.Devices.SingleAsync(d => d.Id == _existing, Token)).RecordReading(reading);
        (await context.Livestock.SingleAsync(a => a.Id == _animal, Token)).ApplyLocation(position, at, liveRevision: 8);
        context.Add(reading);
        await context.SaveChangesAsync(Token);
    }

    private async Task AssertBothKeptAsync()
    {
        await using var context = Context();
        var row = await context.Devices.SingleAsync(d => d.Id == _existing, Token);
        var at = Now.AddMinutes(1);
        Assert.Equal(("North mob", 1), (row.Label, row.Version));
        Assert.Equal((14d, -37.002, 145.002, at, at),
            (row.LastBatteryPercent, row.LastLatitude, row.LastLongitude, row.LastRecordedAt, row.LastReceivedAt));
        Assert.Equal(2, await context.Telemetry.CountAsync(t => t.DeviceId == _existing, Token));
    }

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

    private async Task ExpectSavedAsync(string label, int version, int newVersion)
    {
        var response = await PutAsync(_existing, new { label, version });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(newVersion, (await RecordAsync(response)).Version);
    }

    private async Task ExpectConflictAsync(string label, int version)
    {
        var before = await DetailAsync(_existing);
        var response = await PutAsync(_existing, new { label, version });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.VersionConflict, await ProblemTypeAsync(response));
        Assert.Equal(before, await DetailAsync(_existing));
    }

    private static async Task<DeviceRecordResponse> RecordAsync(HttpResponseMessage response) =>
        Assert.IsType<DeviceRecordResponse>(await response.Content.ReadFromJsonAsync<DeviceRecordResponse>(Token));

    private async Task<DeviceDetailResponse> DetailAsync(long id) =>
        Assert.IsType<DeviceDetailResponse>(await Client.GetFromJsonAsync<DeviceDetailResponse>(
            new Uri($"{Collection}/{id}", UriKind.Relative), Token));

    private async Task<DeviceListResponse> ListAsync() =>
        Assert.IsType<DeviceListResponse>(await Client.GetFromJsonAsync<DeviceListResponse>(
            new Uri(Collection, UriKind.Relative), Token));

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
        return await context.Devices.CountAsync(Token);
    }

    /// <summary>Every row and field a device write must not touch, leaving out the label and version.</summary>
    private async Task<string> EverythingElseAsync()
    {
        await using var context = Context();
        return JsonSerializer.Serialize(new object[]
        {
            await context.Farms.AsNoTracking().ToListAsync(Token),
            await context.Livestock.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.DeviceAssignments.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.PaddockAssignments.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.Telemetry.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.Alerts.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Token),
            await context.Devices.AsNoTracking().Where(x => x.Id == _existing || x.Id == _other).OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id, x.FarmId, x.DeviceIdentifier, x.NormalisedIdentifier, x.LastBatteryPercent,
                    x.LastLatitude, x.LastLongitude, x.LastRecordedAt, x.LastReceivedAt,
                }).ToListAsync(Token),
        });
    }
}
