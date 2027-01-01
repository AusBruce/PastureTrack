using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Features.Assignments;
using PastureTrack.Api.Features.Devices;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>A clock that moves only when a test moves it.</summary>
internal sealed class ManualTimeProvider(DateTime now) : TimeProvider
{
    public DateTime Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
}

/// <summary>
/// AC-022.1 to AC-022.4. Each test has its own database, holding two animals, an archived one and
/// three collars that nothing wears. The first animal has a reading from the first collar, an alert
/// and a paddock.
/// </summary>
public sealed class AssignmentCommandTests : IAsyncLifetime
{
    private const string Collection = "/api/v1/device-assignments";

    private static readonly DateTime Start = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory = new();
    private readonly ManualTimeProvider _clock = new(Start);
    private WebApplicationFactory<Program> _host = null!;
    private HttpClient _client = null!;

    private long _a;
    private long _b;
    private long _archived;
    private long _x;
    private long _y;
    private long _z;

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

        var a = new Domain.Livestock(farm.Id, "LV-0001", LivestockType.Cattle, "Willow");
        var b = new Domain.Livestock(farm.Id, "LV-0002", LivestockType.Sheep);
        var archived = new Domain.Livestock(farm.Id, "LV-0003", LivestockType.Cattle);
        archived.Archive(Start.AddDays(-1));
        Device[] collars = [new(farm.Id, "COL-0001", "Red strap"), new(farm.Id, "COL-0002"), new(farm.Id, "COL-0003", "Spare")];
        var paddock = new Paddock(farm.Id, "North", [new(0, 0), new(0, 1), new(1, 1)]);
        context.AddRange(a, b, archived, paddock);
        context.AddRange(collars);
        await context.SaveChangesAsync(Token);
        (_a, _b, _archived) = (a.Id, b.Id, archived.Id);
        (_x, _y, _z) = (collars[0].Id, collars[1].Id, collars[2].Id);

        var position = new GeoCoordinate(-37.001, 145.001);
        var at = Start.AddMinutes(-1);
        var reading = new Telemetry(_x, _a, position, 15, at, at);
        collars[0].RecordReading(reading);
        a.ApplyLocation(position, at, farm.NextLiveRevision());
        context.AddRange(reading, new PaddockAssignment(paddock.Id, _a, Start.AddDays(-7)),
            Alert.BoundaryBreach(_a, at), Alert.LowBattery(_x, at));
        await context.SaveChangesAsync(Token);
    }

    public ValueTask DisposeAsync()
    {
        _host.Dispose();
        _factory.Dispose();
        return ValueTask.CompletedTask;
    }

    // Assigning

    [Fact]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-004")]
    [Trait("Rule", "BR-012")]
    public async Task AC022_1_PutsAFreeCollarOnAnAnimalThatHasNone()
    {
        var untouched = await UntouchedAsync();
        var revision = await RevisionAsync();

        var response = await AssignAsync(_a, _x);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await BodyAsync(response);
        Assert.Equal(new AssignmentResponse(created.Id, _a, _x, Start, null, null), created);
        Assert.Equal((revision + 1, revision + 1), (await RevisionAsync(), (await AnimalAsync(_a)).LiveRevision));
        Assert.Equal(untouched, await UntouchedAsync());

        var animal = await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_a}");
        Assert.Equal((_x, created.Id), (animal.Collar!.Id, animal.Collar.AssignmentId));
        // The earlier reading is the animal's own, but was not sent during this assignment.
        Assert.True(animal.LastLocation!.IsStale);
        var device = await GetAsync<DeviceDetailResponse>($"/api/v1/devices/{_x}");
        Assert.Equal((_a, (long?)created.Id), (device.Livestock!.Id, device.AssignmentId));
    }

    [Fact]
    public async Task AnAssignmentStampsAnAnimalThatHasNeverBeenLocated()
    {
        var revision = await RevisionAsync();

        await AssignedAsync(_b, _y);

        var animal = await AnimalAsync(_b);
        Assert.Equal((revision + 1, false, (DateTime?)null), (animal.LiveRevision, animal.LocationStale, animal.LastLocationRecordedAt));
    }

    [Fact]
    public async Task TimesSentByTheCallerAreIgnored()
    {
        var response = await SendAsync(Collection,
            $$"""{ "livestockId": {{_a}}, "deviceId": {{_x}}, "startedAt": "2020-01-01T00:00:00Z", "endedAt": "2020-01-02T00:00:00Z" }""");

        var created = await BodyAsync(response);
        Assert.Equal((Start, (DateTime?)null), (created.StartedAt, created.EndedAt));
    }

    // Replacing

    [Fact]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-004")]
    public async Task AC022_3_ReplacesTheCollarAtOneInstantAsOneChange()
    {
        var first = await AssignedAsync(_a, _x);
        var untouched = await UntouchedAsync();
        var revision = await RevisionAsync();
        _clock.Now = Start.AddHours(1);

        var response = await ReplaceAsync(_a, _y, first.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var second = await BodyAsync(response);
        Assert.Equal(
            new AssignmentResponse(second.Id, _a, _y, _clock.Now, null, new ReplacedAssignment(first.Id, _x, _clock.Now)),
            second);
        Assert.Equal([(first.Id, _a, _x, Start, (DateTime?)_clock.Now), (second.Id, _a, _y, _clock.Now, null)], await RowsAsync());
        Assert.Equal(revision + 1, await RevisionAsync());
        Assert.Equal(untouched, await UntouchedAsync());
        Assert.Null((await GetAsync<DeviceDetailResponse>($"/api/v1/devices/{_x}")).Livestock);
    }

    // Removing

    [Fact]
    [Trait("Rule", "BR-013")]
    public async Task AC022_4_EndsTheAssignmentKeepsItAndLeavesTheLocationStale()
    {
        var first = await AssignedAsync(_a, _x);
        var untouched = await UntouchedAsync();
        var revision = await RevisionAsync();
        _clock.Now = Start.AddHours(1);

        var response = await EndAsync(first.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new AssignmentResponse(first.Id, _a, _x, Start, _clock.Now, null), await BodyAsync(response));
        Assert.Equal([(first.Id, _a, _x, Start, (DateTime?)_clock.Now)], await RowsAsync());
        var animal = await AnimalAsync(_a);
        Assert.Equal((revision + 1, revision + 1, true, -37.001), (await RevisionAsync(), animal.LiveRevision, animal.LocationStale, animal.LastLatitude));
        Assert.Equal(untouched, await UntouchedAsync());

        var detail = await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_a}");
        Assert.Null(detail.Collar);
        Assert.True(detail.LastLocation!.IsStale);
        var device = await GetAsync<DeviceDetailResponse>($"/api/v1/devices/{_x}");
        Assert.Equal((null, (long?)null, "Stale"), (device.Livestock, device.AssignmentId, device.LastLocation!.Freshness));
    }

    [Fact]
    public async Task ACollarPutBackOnTheSameAnimalIsASeparateAssignment()
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        await EndAsync(first.Id);

        var second = await AssignedAsync(_a, _x); // at the instant the first ended

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, (await RowsAsync()).Length);
    }

    [Fact]
    public async Task ACollarThatHasMovedShowsTheNewAnimalNothingOfTheOld()
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        await EndAsync(first.Id);

        await AssignedAsync(_b, _x);

        Assert.Null((await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_b}")).LastLocation);
        Assert.True((await GetAsync<LivestockDetailResponse>($"/api/v1/livestock/{_a}")).LastLocation!.IsStale);
    }

    // Refusals

    [Theory]
    [InlineData("{}", "deviceId,livestockId")]
    [InlineData("""{ "livestockId": 0, "deviceId": -1 }""", "deviceId,livestockId")]
    [InlineData("""{ "livestockId": 1, "deviceId": 1, "replaceExisting": true }""", "expectedAssignmentId")]
    [InlineData("""{ "livestockId": 1, "deviceId": 1, "expectedAssignmentId": 4 }""", "expectedAssignmentId")]
    public async Task AnInvalidRequestNamesItsFieldsAndWritesNothing(string body, string fields)
    {
        var before = await EverythingAsync();

        var response = await SendAsync(Collection, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await JsonAsync(response)).GetProperty("errors");
        Assert.Equal(fields, string.Join(',', errors.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("""{ "livestockId": "one" }""")]
    public async Task ABodyThatCannotBeReadIsA400(string body) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(Collection, body)).StatusCode);

    // What a page on another origin can send without asking first, including a body of no declared type.
    [Theory]
    [InlineData("{}", "text/plain", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("{}", "application/x-www-form-urlencoded", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("{}", null, HttpStatusCode.UnsupportedMediaType)]
    [InlineData(null, null, HttpStatusCode.BadRequest)]
    public async Task ACommandThatNeedsNoPreflightIsRefused(string? body, string? contentType, HttpStatusCode expected)
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        var before = await EverythingAsync();
        var content = body is null ? null : new ByteArrayContent(Encoding.UTF8.GetBytes(body));
        if (contentType is not null)
        {
            content!.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        }

        var response = await _client.PostAsync(new Uri($"{Collection}/{first.Id}/end", UriKind.Relative), content, Token);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task UnknownRecordsAre404sThatSayWhich()
    {
        await AssertRefusedAsync(() => AssignAsync(999, _x), HttpStatusCode.NotFound, ProblemTypes.LivestockNotFound);
        await AssertRefusedAsync(() => AssignAsync(_a, 999), HttpStatusCode.NotFound, ProblemTypes.DeviceNotFound);
        await AssertRefusedAsync(() => EndAsync(999), HttpStatusCode.NotFound, ProblemTypes.AssignmentNotFound);
    }

    [Fact]
    public async Task AnArchivedAnimalCannotBeGivenACollar() =>
        await AssertRefusedAsync(() => AssignAsync(_archived, _x), HttpStatusCode.Conflict, ProblemTypes.LivestockArchived);

    [Fact]
    [Trait("Rule", "BR-003")]
    public async Task AC022_2_AnAnimalThatHasACollarIsNotGivenAnotherWithoutAReplacement()
    {
        await AssignedAsync(_a, _x);

        await AssertRefusedAsync(() => AssignAsync(_a, _y), HttpStatusCode.Conflict, ProblemTypes.AnimalAlreadyAssigned);
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task AC022_2_ACollarOnAnotherAnimalIsRefusedAndItsWearerNamed()
    {
        await AssignedAsync(_a, _x);

        var response = await AssertRefusedAsync(
            () => AssignAsync(_b, _x), HttpStatusCode.Conflict, ProblemTypes.DeviceAlreadyAssigned);

        var wearer = (await JsonAsync(response)).GetProperty("wearer");
        Assert.Equal((_a, "LV-0001"), (wearer.GetProperty("id").GetInt64(), wearer.GetProperty("identifier").GetString()));
    }

    [Fact]
    public async Task AReplacementNeverTakesACollarOffAnotherAnimal()
    {
        var first = await AssignedAsync(_a, _x);
        await AssignedAsync(_b, _y);
        _clock.Now = Start.AddHours(1);

        await AssertRefusedAsync(() => ReplaceAsync(_a, _y, first.Id), HttpStatusCode.Conflict, ProblemTypes.DeviceAlreadyAssigned);
        // Nor does replacing a collar with itself start a second period.
        await AssertRefusedAsync(() => ReplaceAsync(_a, _x, first.Id), HttpStatusCode.Conflict, ProblemTypes.DeviceAlreadyAssigned);
    }

    [Fact]
    public async Task AStaleConfirmationChangesNothing()
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        var second = await BodyAsync(await ReplaceAsync(_a, _y, first.Id));
        _clock.Now = Start.AddHours(2);

        await AssertRefusedAsync(() => ReplaceAsync(_a, _z, first.Id), HttpStatusCode.Conflict, ProblemTypes.AssignmentChanged);
        await AssertRefusedAsync(() => EndAsync(first.Id), HttpStatusCode.Conflict, ProblemTypes.AssignmentEnded);
        // Another animal's assignment is not this one's.
        var other = await AssignedAsync(_b, _x);
        await AssertRefusedAsync(() => ReplaceAsync(_a, _z, other.Id), HttpStatusCode.Conflict, ProblemTypes.AssignmentChanged);
        Assert.Null((await RowsAsync()).Single(r => r.Id == second.Id).EndedAt);
    }

    [Fact]
    public async Task ReplacingOnAnAnimalThatNoLongerWearsAnythingIsRefused()
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        await EndAsync(first.Id);

        await AssertRefusedAsync(() => ReplaceAsync(_a, _y, first.Id), HttpStatusCode.Conflict, ProblemTypes.AssignmentChanged);
    }

    // Times

    [Fact]
    public async Task APeriodOfNoLengthIsNeverWritten()
    {
        var first = await AssignedAsync(_a, _x);

        await AssertRefusedAsync(() => EndAsync(first.Id), HttpStatusCode.Conflict, ProblemTypes.AssignmentTimeConflict);
        await AssertRefusedAsync(() => ReplaceAsync(_a, _y, first.Id), HttpStatusCode.Conflict, ProblemTypes.AssignmentTimeConflict);

        _clock.Now = Start.AddTicks(1);
        Assert.Equal(HttpStatusCode.OK, (await EndAsync(first.Id)).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClockThatSteppedBackCannotMakePeriodsOverlap(bool sameCollar)
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        await EndAsync(first.Id);
        _clock.Now = Start.AddMinutes(30);

        await AssertRefusedAsync(
            () => sameCollar ? AssignAsync(_b, _x) : AssignAsync(_a, _y),
            HttpStatusCode.Conflict, ProblemTypes.AssignmentTimeConflict);
    }

    // Integrity

    [Fact]
    public async Task AReplacementThatFailsAfterEndingTheOldAssignmentLeavesItAsItWas()
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        await using (var context = Context())
        {
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER forced_failure BEFORE INSERT ON DeviceAssignments BEGIN SELECT RAISE(ABORT, 'forced'); END",
                Token);
        }

        var before = await EverythingAsync();

        var response = await ReplaceAsync(_a, _y, first.Id);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    // Concurrency

    public enum Race
    {
        OneCollarTwoAnimals,
        OneAnimalTwoCollars,
        TwoReplacements,
        ReplacementAndRemoval,
        AssignmentAndStaleReplacement,
        TwoRemovals,
    }

    [Theory]
    [InlineData(Race.OneCollarTwoAnimals)]
    [InlineData(Race.OneAnimalTwoCollars)]
    [InlineData(Race.TwoReplacements)]
    [InlineData(Race.ReplacementAndRemoval)]
    [InlineData(Race.AssignmentAndStaleReplacement)]
    [InlineData(Race.TwoRemovals)]
    [Trait("Rule", "BR-003")]
    [Trait("Rule", "BR-004")]
    public async Task AC022_2_OfTwoSimultaneousCommandsExactlyOneTakesEffect(Race race)
    {
        for (var round = 0; round < 8; round++)
        {
            _clock.Now = Start.AddHours(round * 10);
            var worn = race is Race.TwoReplacements or Race.ReplacementAndRemoval or Race.TwoRemovals
                ? await AssignedAsync(_a, _x)
                : null;
            _clock.Now = _clock.Now.AddHours(1);
            var revision = await RevisionAsync();
            var rows = (await RowsAsync()).Length;

            Func<Task<HttpResponseMessage>>[] commands = race switch
            {
                Race.OneCollarTwoAnimals => [() => AssignAsync(_a, _x), () => AssignAsync(_b, _x)],
                Race.OneAnimalTwoCollars => [() => AssignAsync(_a, _x), () => AssignAsync(_a, _y)],
                Race.TwoReplacements => [() => ReplaceAsync(_a, _y, worn!.Id), () => ReplaceAsync(_a, _z, worn!.Id)],
                Race.ReplacementAndRemoval => [() => ReplaceAsync(_a, _y, worn!.Id), () => EndAsync(worn!.Id)],
                Race.AssignmentAndStaleReplacement => [() => AssignAsync(_a, _x), () => ReplaceAsync(_a, _y, 999)],
                _ => [() => EndAsync(worn!.Id), () => EndAsync(worn!.Id)],
            };
            using var together = new Barrier(2);
            var responses = await Task.WhenAll(commands.Select(command => Task.Run(
                async () =>
                {
                    together.SignalAndWait(Token);
                    return await command();
                }, Token)));

            var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
            var loser = Assert.Single(responses, r => !r.IsSuccessStatusCode);
            Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
            var endedFirst = winner.StatusCode == HttpStatusCode.OK;
            Assert.Equal(
                race switch
                {
                    Race.OneCollarTwoAnimals => ProblemTypes.DeviceAlreadyAssigned,
                    Race.OneAnimalTwoCollars => ProblemTypes.AnimalAlreadyAssigned,
                    Race.TwoReplacements or Race.AssignmentAndStaleReplacement => ProblemTypes.AssignmentChanged,
                    Race.ReplacementAndRemoval when endedFirst => ProblemTypes.AssignmentChanged,
                    _ => ProblemTypes.AssignmentEnded,
                },
                (await JsonAsync(loser)).GetProperty("type").GetString());
            Assert.Equal(revision + 1, await RevisionAsync());
            var added = race == Race.TwoRemovals || (race == Race.ReplacementAndRemoval && endedFirst) ? 0 : 1;
            Assert.Equal(rows + added, (await RowsAsync()).Length);
            await AssertInvariantsAsync();

            // Free both animals for the next round.
            _clock.Now = _clock.Now.AddHours(1);
            foreach (var open in (await RowsAsync()).Where(r => r.EndedAt is null))
            {
                Assert.Equal(HttpStatusCode.OK, (await EndAsync(open.Id)).StatusCode);
            }
        }
    }

    [Fact]
    public async Task ALabelEditAndAnAssignmentDoNotConflict()
    {
        var opened = await GetAsync<DeviceDetailResponse>($"/api/v1/devices/{_x}");

        await AssignedAsync(_a, _x);
        var saved = await _client.PutAsJsonAsync($"/api/v1/devices/{_x}", new { label = "North mob", version = opened.Version }, Token);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var device = await GetAsync<DeviceDetailResponse>($"/api/v1/devices/{_x}");
        Assert.Equal(("North mob", _a), (device.Label, device.Livestock!.Id));
    }

    [Fact]
    public async Task ACommandWaitsForAReadingBeingStoredAndLeavesItAlone()
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        var recorded = Start.AddMinutes(30);
        await using var context = Context();
        await using var ingestion = await context.Database.BeginTransactionAsync(Token); // takes the lock
        var command = Task.Run(() => EndAsync(first.Id), Token);
        await Task.Delay(300, Token);
        Assert.False(command.IsCompleted);

        context.Add(new Telemetry(_x, _a, new GeoCoordinate(-37.002, 145.002), 14, recorded, recorded));
        await context.SaveChangesAsync(Token);
        await ingestion.CommitAsync(Token);

        Assert.Equal(HttpStatusCode.OK, (await command).StatusCode);
        await using var after = Context();
        var reading = await after.Telemetry.SingleAsync(t => t.RecordedAt == recorded, Token);
        var history = await after.DeviceAssignments.Where(a => a.DeviceId == _x).ToListAsync(Token);
        Assert.Equal((_a, (long?)_a), (reading.LivestockId, DeviceAssignment.WearerAt(history, recorded)));
    }

    [Fact]
    public async Task AReplacementThatNeverGetsTheLockIsA503AndWritesNothing()
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        var before = await EverythingAsync();
        await using var holder = new SqliteConnection($"Data Source={_factory.DatabasePath}");
        await holder.OpenAsync(Token);
        await using var held = holder.BeginTransaction(deferred: false);

        var response = await ReplaceAsync(_a, _y, first.Id);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(1), response.Headers.RetryAfter?.Delta);
        Assert.Equal(ProblemTypes.DatabaseBusy, (await JsonAsync(response)).GetProperty("type").GetString());
        await held.RollbackAsync(Token);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task RepeatingACommandWhoseAnswerWasLostHasNoSecondEffect()
    {
        using var client = _host.CreateDefaultClient(new LoseFirstResponse());
        var body = new { livestockId = _a, deviceId = _x };

        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsJsonAsync(Collection, body, Token));
        var again = await client.PostAsJsonAsync(Collection, body, Token);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(ProblemTypes.AnimalAlreadyAssigned, (await JsonAsync(again)).GetProperty("type").GetString());
        Assert.Single(await RowsAsync());
    }

    // Write access

    [Theory]
    [InlineData("Production", "false")]
    [InlineData("Staging", "false")]
    [InlineData("Development", "true")]
    [InlineData("Development", "")]
    public async Task NothingCanBeAssignedWithoutBothDevelopmentAndAnExplicitOptIn(string environment, string readOnly)
    {
        var first = await AssignedAsync(_a, _x);
        _clock.Now = Start.AddHours(1);
        var before = await EverythingAsync();
        await using var host = _host.WithWebHostBuilder(
            builder => builder.UseEnvironment(environment).UseSetting("ReadOnly:Enabled", readOnly));
        using var client = host.CreateClient();

        var assign = await client.PostAsJsonAsync(Collection, new { livestockId = _b, deviceId = _y }, Token);
        var end = await client.PostAsJsonAsync($"{Collection}/{first.Id}/end", new { }, Token);

        // The collection still answers reads, so a write to it is a method that does not exist there.
        Assert.Equal((HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound), (assign.StatusCode, end.StatusCode));
        var history = await client.GetAsync($"{Collection}?livestockId={_a}", Token);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        var capabilities = await client.GetFromJsonAsync<CapabilitiesResponse>("/api/v1/capabilities", Token);
        Assert.False(capabilities!.AssignmentWrites);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task TheLocalDevelopmentSettingsSayThatCollarsCanBeAssigned() =>
        Assert.True((await GetAsync<CapabilitiesResponse>("/api/v1/capabilities")).AssignmentWrites);

    // Finding a collar

    [Theory]
    [InlineData("", "COL-0001,COL-0002,COL-0003")]
    [InlineData("assignment=Unassigned", "COL-0002,COL-0003")]
    [InlineData("assignment=assigned", "COL-0001")]
    [InlineData("search=col-0002", "COL-0002")]
    [InlineData("search=%20strap%20", "COL-0001")]
    [InlineData("search=spare&assignment=Unassigned", "COL-0003")]
    [InlineData("search=strap&assignment=Unassigned", "")]
    [InlineData("search=%25", "")]
    public async Task CollarsCanBeSearchedByIdOrLabelAndByWhetherTheyAreWorn(string query, string expected)
    {
        await AssignedAsync(_a, _x);

        var list = await GetAsync<DeviceListResponse>($"/api/v1/devices?{query}");

        Assert.Equal(expected, string.Join(',', list.Items.Select(i => i.Identifier)));
        Assert.Equal(list.Items.Count, list.TotalCount);
    }

    [Fact]
    public async Task AFilteredListPagesOverTheMatchesOnly()
    {
        await AssignedAsync(_a, _x);

        var list = await GetAsync<DeviceListResponse>("/api/v1/devices?assignment=Unassigned&pageSize=1&page=2");

        Assert.Equal((2, "COL-0003"), (list.TotalCount, Assert.Single(list.Items).Identifier));
    }

    [Theory]
    [InlineData("assignment=1", "assignment")]
    [InlineData("assignment=Both", "assignment")]
    public async Task AnUnknownFilterValueIsA400(string query, string field) => await AssertInvalidAsync(query, field);

    [Fact]
    public async Task ASearchLongerThanAHundredCharactersIsA400()
    {
        await AssertInvalidAsync($"search={new string('a', 101)}", "search");
        Assert.Empty((await GetAsync<DeviceListResponse>($"/api/v1/devices?search={new string('a', 100)}")).Items);
    }

    // Helpers

    private PastureTrackDbContext Context()
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(_factory.DatabasePath);
        return new PastureTrackDbContext(options.Options);
    }

    private Task<HttpResponseMessage> AssignAsync(long animal, long collar) =>
        _client.PostAsJsonAsync(Collection, new { livestockId = animal, deviceId = collar }, Token);

    private Task<HttpResponseMessage> ReplaceAsync(long animal, long collar, long expected) =>
        _client.PostAsJsonAsync(
            Collection,
            new { livestockId = animal, deviceId = collar, replaceExisting = true, expectedAssignmentId = expected },
            Token);

    private Task<HttpResponseMessage> EndAsync(long id) =>
        _client.PostAsJsonAsync($"{Collection}/{id}/end", new { }, Token);

    private Task<HttpResponseMessage> SendAsync(string path, string body) =>
        _client.PostAsync(new Uri(path, UriKind.Relative), new StringContent(body, Encoding.UTF8, "application/json"), Token);

    private async Task<AssignmentResponse> AssignedAsync(long animal, long collar)
    {
        var response = await AssignAsync(animal, collar);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await BodyAsync(response);
    }

    private static async Task<AssignmentResponse> BodyAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<AssignmentResponse>(Token))!;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        // As text, so that one response can be read more than once.
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Token));

    private async Task<T> GetAsync<T>(string path) =>
        (await _client.GetFromJsonAsync<T>(new Uri(path, UriKind.Relative), Token))!;

    private async Task AssertInvalidAsync(string query, string field)
    {
        var response = await _client.GetAsync(new Uri($"/api/v1/devices?{query}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty(field, out _));
    }

    private async Task<HttpResponseMessage> AssertRefusedAsync(
        Func<Task<HttpResponseMessage>> command, HttpStatusCode status, string type)
    {
        var before = await EverythingAsync();
        var response = await command();

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(type, (await JsonAsync(response)).GetProperty("type").GetString());
        Assert.Equal(before, await EverythingAsync());
        return response;
    }

    private async Task<long> RevisionAsync()
    {
        await using var context = Context();
        return (await context.Farms.SingleAsync(Token)).LiveRevision;
    }

    private async Task<Domain.Livestock> AnimalAsync(long id)
    {
        await using var context = Context();
        return await context.Livestock.SingleAsync(a => a.Id == id, Token);
    }

    private async Task<(long Id, long Animal, long Collar, DateTime StartedAt, DateTime? EndedAt)[]> RowsAsync()
    {
        await using var context = Context();
        var rows = await context.DeviceAssignments.OrderBy(a => a.Id).ToListAsync(Token);
        return [.. rows.Select(a => (a.Id, a.LivestockId, a.DeviceId, a.StartedAt, a.EndedAt))];
    }

    /// <summary>BR-003 and BR-004: one open period each, and no two periods of a collar or animal overlap.</summary>
    private async Task AssertInvariantsAsync()
    {
        var rows = await RowsAsync();
        foreach (var group in rows.GroupBy(r => r.Animal).Concat(rows.GroupBy(r => r.Collar)))
        {
            Assert.True(group.Count(r => r.EndedAt is null) <= 1);
            var ordered = group.OrderBy(r => r.StartedAt).ToList();
            Assert.All(ordered.Zip(ordered.Skip(1)), pair => Assert.True(pair.First.EndedAt <= pair.Second.StartedAt));
        }
    }

    /// <summary>What no assignment command may write.</summary>
    private async Task<string> UntouchedAsync()
    {
        await using var context = Context();
        return JsonSerializer.Serialize(new
        {
            Telemetry = await context.Telemetry.OrderBy(t => t.Id).ToListAsync(Token),
            Alerts = await context.Alerts.OrderBy(a => a.Id).ToListAsync(Token),
            Paddocks = await context.PaddockAssignments.OrderBy(a => a.Id).ToListAsync(Token),
            Devices = await context.Devices.OrderBy(d => d.Id).ToListAsync(Token),
            Animals = await context.Livestock.OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.Name, a.Version, a.LastLatitude, a.LastLongitude, a.LastLocationRecordedAt })
                .ToListAsync(Token),
        });
    }

    private async Task<string> EverythingAsync()
    {
        await using var context = Context();
        return await UntouchedAsync() + JsonSerializer.Serialize(new
        {
            Assignments = await context.DeviceAssignments.OrderBy(a => a.Id).ToListAsync(Token),
            Animals = await context.Livestock.OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.LocationStale, a.LiveRevision })
                .ToListAsync(Token),
            Revision = (await context.Farms.SingleAsync(Token)).LiveRevision,
        });
    }
}
