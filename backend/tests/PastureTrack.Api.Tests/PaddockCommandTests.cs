using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Tests;

/// <summary>FR-008: AC-008.1 to AC-008.5.</summary>
public sealed class PaddockCommandTests : PaddockFixture
{
    private Task<HttpResponseMessage> CreateAsync(string name, string corners = Square) =>
        PostAsync("/api/v1/paddocks", Paddock(name, corners));

    private Task<HttpResponseMessage> ChangeAsync(long id, string name, int version, string corners = Square) =>
        SendAsync(HttpMethod.Put, $"/api/v1/paddocks/{id}", Paddock(name, corners, version));

    private Task<HttpResponseMessage> RetireAsync(long id, int version = 0) =>
        SendAsync(HttpMethod.Delete, $"/api/v1/paddocks/{id}?version={version}");

    [Fact]
    public async Task AC008_1_CreatesAPaddockWithNamedCoordinatesInTheOrderDrawn()
    {
        var revision = await RevisionAsync();

        // Closed by repeating the first corner, which is not stored twice.
        using var response = await CreateAsync("  River flat ",
            "[[-36.70,144.20],[-36.70,144.21],[-36.71,144.21],[-36.71,144.20],[-36.70,144.20]]");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await JsonAsync(response);
        var id = created.GetProperty("id").GetInt64();
        Assert.Equal($"/api/v1/paddocks/{id}", response.Headers.Location?.OriginalString);
        Assert.Equal(("River flat", 0, 0),
            (created.GetProperty("name").GetString(), created.GetProperty("version").GetInt32(),
                created.GetProperty("assignedAnimals").GetInt32()));
        await using var context = Context();
        var stored = await context.Paddocks.SingleAsync(p => p.Id == id, Token);
        Assert.Equal(
            "[{\"latitude\":-36.7,\"longitude\":144.2},{\"latitude\":-36.7,\"longitude\":144.21},"
            + "{\"latitude\":-36.71,\"longitude\":144.21},{\"latitude\":-36.71,\"longitude\":144.2}]",
            stored.BoundaryJson);
        Assert.Equal(revision + 1, await RevisionAsync());
        Assert.Contains((await GetAsync("/api/v1/paddocks")).EnumerateArray(), p => p.GetProperty("id").GetInt64() == id);
        var mapped = (await GetAsync("/api/v1/map/paddocks")).EnumerateArray().Single(p => p.GetProperty("id").GetInt64() == id);
        Assert.Equal(4, mapped.GetProperty("boundary").GetArrayLength());
        Assert.Equal(-36.7, mapped.GetProperty("boundary")[0].GetProperty("latitude").GetDouble());
    }

    [Theory]
    [InlineData("[[0,0],[0,1],[1,0]]")]
    [InlineData("[[0,0],[0,3],[1,3],[1,1],[3,1],[3,0]]")] // concave
    [InlineData("[[90,180],[90,179],[89,180]]")] // the limits themselves
    public async Task ATriangleAndAComplexShapeAreAccepted(string corners)
    {
        using var response = await CreateAsync("Shape", corners);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData("", Square, "name", "Enter a paddock name.")]
    [InlineData("   ", Square, "name", "Enter a paddock name.")]
    [InlineData("X", "[]", "boundary", "Give at least three different points.")]
    [InlineData("X", "[[0,0],[0,1]]", "boundary", "Give at least three different points.")]
    [InlineData("X", "[[0,0],[0,1],[0,0]]", "boundary", "Give at least three different points.")]
    [InlineData("X", "[[0,0],[0,1],[0,1],[1,0]]", "boundary", "Point 3 repeats point 2. Give each point once.")]
    [InlineData("X", "[[0,0],[0,1],[0,2]]", "boundary", "The points lie on one line, so the boundary encloses no area.")]
    [InlineData("X", "[[0,0],[1,1],[1,0],[0,1]]", "boundary",
        "The boundary crosses or touches itself near latitude 0.500000, longitude 0.500000.")]
    [InlineData("X", "[[0,0],[0,1],[90.1,0]]", "boundary[2].latitude", "Enter a latitude from -90 to 90.")]
    [InlineData("X", "[[0,0],[0,-180.1],[1,0]]", "boundary[1].longitude", "Enter a longitude from -180 to 180.")]
    [Trait("Rule", "BR-009")]
    public async Task AC008_2_And_3_RefusesInvalidInputWithASpecificMessageAndStoresNothing(
        string name, string corners, string field, string message)
    {
        var before = await EverythingAsync();

        using var response = await CreateAsync(name, corners);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(message, (await JsonAsync(response)).GetProperty("errors").GetProperty(field)[0].GetString());
        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("""{"name":"X","boundary":[{"latitude":0},{"latitude":0,"longitude":1},{"latitude":1,"longitude":0}]}""", "boundary[0].longitude")]
    [InlineData("""{"name":"X","boundary":[null,{"latitude":0,"longitude":1},{"latitude":1,"longitude":0}]}""", "boundary[0].latitude")]
    [InlineData("""{"name":"X"}""", "boundary")]
    [InlineData("""{}""", "name")]
    public async Task AMissingValueIsNeverReadAsZero(string body, string field)
    {
        using var response = await PostAsync("/api/v1/paddocks", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty(field, out _));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"name":"X","boundary":"square"}""")]
    [InlineData("""{"name":"X","boundary":[{"latitude":"NaN","longitude":0}]}""")]
    [InlineData("""{"name":"X","boundary":[{"latitude":1e400,"longitude":0}]}""")]
    public async Task AMalformedBodyIsRefusedWithoutDetail(string body)
    {
        var before = await EverythingAsync();

        using var response = await PostAsync("/api/v1/paddocks", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task TooManyPointsOrTooLongANameAreRefused()
    {
        var many = "[" + string.Join(',', Enumerable.Range(0, 300).Select(i => $"[0,{i}]")) + "]";

        using var points = await CreateAsync("X", many);
        using var name = await CreateAsync(new string('n', 101));

        Assert.Equal("Use at most 200 points.",
            (await JsonAsync(points)).GetProperty("errors").GetProperty("boundary")[0].GetString());
        Assert.Equal("Use at most 100 characters.",
            (await JsonAsync(name)).GetProperty("errors").GetProperty("name")[0].GetString());
    }

    [Theory]
    [InlineData("North")]
    [InlineData(" nORTH ")]
    public async Task AC008_1_ANameIsUniqueHoweverItIsTyped(string name)
    {
        var before = await EverythingAsync();

        using var created = await CreateAsync(name);
        using var renamed = await ChangeAsync(South, name, 0);

        foreach (var response in new[] { created, renamed })
        {
            var problem = await ProblemAsync(response, HttpStatusCode.Conflict, ProblemTypes.DuplicateName);
            Assert.StartsWith("Another paddock has this name.",
                problem.GetProperty("errors").GetProperty("name")[0].GetString());
        }

        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task ChangingTheBoundaryMovesTheVersionAndNothingElseAboutAnimals()
    {
        var animals = await GetAsync("/api/v1/map/positions");
        var revision = await RevisionAsync();

        using var response = await ChangeAsync(North, "North", 0);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await JsonAsync(response);
        Assert.Equal((1, 2), (changed.GetProperty("version").GetInt32(), changed.GetProperty("assignedAnimals").GetInt32()));
        Assert.Equal(-36.7, changed.GetProperty("boundary")[0].GetProperty("latitude").GetDouble());
        Assert.Equal(revision + 1, await RevisionAsync());
        // No position is moved or made up.
        Assert.Equal(
            animals.GetProperty("items").ToString(),
            (await GetAsync("/api/v1/map/positions")).GetProperty("items").ToString());
        await using var context = Context();
        Assert.Equal(2, await context.PaddockAssignments.CountAsync(a => a.PaddockId == North && a.EndedAt == null, Token));
    }

    [Fact]
    public async Task SavingTheSameValuesChangesNothing()
    {
        await ChangeAsync(South, "South", 0);
        var before = await EverythingAsync();

        using var again = await ChangeAsync(South, "South", 1);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task AStaleChangeIsRefusedAndTheNewerOneStands()
    {
        using var first = await ChangeAsync(South, "Southern", 0);
        var before = await EverythingAsync();

        using var second = await ChangeAsync(South, "Lower", 0);

        await ProblemAsync(second, HttpStatusCode.Conflict, ProblemTypes.VersionConflict);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task TwoChangesAtOnceLetExactlyOneThrough()
    {
        for (var version = 0; version < 6; version++)
        {
            var seen = version;
            var responses = await TogetherAsync(
                () => ChangeAsync(South, $"A{seen}", seen),
                () => ChangeAsync(South, $"B{seen}", seen));

            var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
            await ProblemAsync(Assert.Single(responses, r => r != winner), HttpStatusCode.Conflict, ProblemTypes.VersionConflict);
        }
    }

    [Fact]
    public async Task ADoubleSubmittedPaddockIsCreatedOnce()
    {
        var responses = await TogetherAsync(() => CreateAsync("Twice"), () => CreateAsync("Twice"));

        var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
        await ProblemAsync(Assert.Single(responses, r => r != winner), HttpStatusCode.Conflict, ProblemTypes.DuplicateName);
        await using var context = Context();
        Assert.Equal(1, await context.Paddocks.CountAsync(p => p.Name == "Twice", Token));
    }

    [Fact]
    public async Task UnknownPaddocksAndAMissingVersionAreRefused()
    {
        using var read = await SendAsync(HttpMethod.Get, "/api/v1/paddocks/999");
        using var change = await ChangeAsync(999, "X", 0);
        using var retire = await RetireAsync(999);
        using var unversioned = await SendAsync(HttpMethod.Put, $"/api/v1/paddocks/{South}", Paddock("X", Square));
        using var bare = await SendAsync(HttpMethod.Delete, $"/api/v1/paddocks/{South}");

        foreach (var response in new[] { read, change, retire })
        {
            await ProblemAsync(response, HttpStatusCode.NotFound, ProblemTypes.PaddockNotFound);
        }

        Assert.Equal(HttpStatusCode.BadRequest, unversioned.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, bare.StatusCode);
    }

    [Fact]
    [Trait("Rule", "BR-011")]
    public async Task AC008_4_AnOccupiedPaddockIsNotRetiredAndSaysHowManyToMove()
    {
        var before = await EverythingAsync();

        using var response = await RetireAsync(North);

        var problem = await ProblemAsync(response, HttpStatusCode.Conflict, ProblemTypes.PaddockOccupied);
        // LV-9 is archived and its assignment ended, so it is not counted.
        Assert.Equal(2, problem.GetProperty("assignedAnimals").GetInt32());
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    [Trait("Rule", "BR-011")]
    public async Task AC008_5_AnEmptyPaddockLeavesListsAndTheMapButKeepsItsRecord()
    {
        using var emptied = await PostAsync("/api/v1/paddock-assignments/end",
            $$"""{"assignmentIds":[{{FirstInNorth}},{{SecondInNorth}}]}""");
        Assert.Equal(HttpStatusCode.OK, emptied.StatusCode);
        var revision = await RevisionAsync();

        using var response = await RetireAsync(North);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(revision + 1, await RevisionAsync());
        Assert.Equal([South], (await GetAsync("/api/v1/paddocks")).EnumerateArray().Select(p => p.GetProperty("id").GetInt64()));
        Assert.Equal([South], (await GetAsync("/api/v1/map/paddocks")).EnumerateArray().Select(p => p.GetProperty("id").GetInt64()));
        Assert.Equal(Start, (await GetAsync($"/api/v1/paddocks/{North}")).GetProperty("retiredAt").GetDateTime());
        await using var context = Context();
        Assert.Equal(3, await context.PaddockAssignments.CountAsync(a => a.PaddockId == North, Token));

        // A lost answer can be asked for again, and the name stays taken.
        var after = await EverythingAsync();
        using var again = await RetireAsync(North);
        using var reused = await CreateAsync("north");
        using var edited = await ChangeAsync(North, "Other", 1);
        using var assigned = await AssignAsync(North, (Loose, null));
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        await ProblemAsync(reused, HttpStatusCode.Conflict, ProblemTypes.DuplicateName);
        await ProblemAsync(edited, HttpStatusCode.Conflict, ProblemTypes.PaddockRetired);
        await ProblemAsync(assigned, HttpStatusCode.Conflict, ProblemTypes.PaddockRetired);
        Assert.Equal(after, await EverythingAsync());
    }

    [Fact]
    public async Task RetiringWhatSomeoneElseHasChangedIsRefused()
    {
        using var changed = await ChangeAsync(South, "Southern", 0);

        using var response = await RetireAsync(South, 0);

        await ProblemAsync(response, HttpStatusCode.Conflict, ProblemTypes.VersionConflict);
    }

    [Fact]
    [Trait("Rule", "BR-011")]
    public async Task RetiringAgainstAssigningLeavesNoAnimalInARetiredPaddock()
    {
        for (var round = 0; round < 8; round++)
        {
            using var created = await CreateAsync($"Race {round}");
            var id = (await JsonAsync(created)).GetProperty("id").GetInt64();
            long? held;
            await using (var context = Context())
            {
                held = (await context.PaddockAssignments
                    .SingleOrDefaultAsync(a => a.LivestockId == Loose && a.EndedAt == null, Token))?.Id;
            }

            Clock.Now = Clock.Now.AddHours(1);
            var responses = await TogetherAsync(() => RetireAsync(id), () => AssignAsync(id, (Loose, held)));

            await using var check = Context();
            var retired = (await check.Paddocks.SingleAsync(p => p.Id == id, Token)).RetiredAt is not null;
            var occupied = await check.PaddockAssignments.AnyAsync(a => a.PaddockId == id && a.EndedAt == null, Token);
            Assert.NotEqual(retired, occupied);
            var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
            await ProblemAsync(Assert.Single(responses, r => r != winner), HttpStatusCode.Conflict,
                retired ? ProblemTypes.PaddockRetired : ProblemTypes.PaddockOccupied);
        }
    }

    [Fact]
    public async Task ALockedDatabaseIsReportedAndNothingIsWritten()
    {
        var before = await EverythingAsync();
        await using (var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False"))
        {
            await connection.OpenAsync(Token);
            await using var transaction = connection.BeginTransaction(deferred: false);

            using var created = await CreateAsync("Busy");
            using var retired = await RetireAsync(South);

            await ProblemAsync(created, HttpStatusCode.ServiceUnavailable, ProblemTypes.DatabaseBusy);
            await ProblemAsync(retired, HttpStatusCode.ServiceUnavailable, ProblemTypes.DatabaseBusy);
        }

        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("Production", "false")]
    [InlineData("Production", "true")]
    [InlineData("Development", "true")]
    public async Task AReadOnlyServerHasNoPaddockWrites(string environment, string readOnly)
    {
        await using var host = Host.WithWebHostBuilder(builder =>
            builder.UseEnvironment(environment).UseSetting("ReadOnly:Enabled", readOnly));
        using var client = host.CreateClient();
        var before = await EverythingAsync();

        async Task<HttpStatusCode> Send(HttpMethod method, string path, string? json = null)
        {
            using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
            if (json is not null)
            {
                request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            }

            using var response = await client.SendAsync(request, Token);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.MethodNotAllowed, await Send(HttpMethod.Post, "/api/v1/paddocks", Paddock("X", Square)));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await Send(HttpMethod.Put, $"/api/v1/paddocks/{South}", Paddock("X", Square, 0)));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await Send(HttpMethod.Delete, $"/api/v1/paddocks/{South}?version=0"));
        Assert.Equal(HttpStatusCode.NotFound, await Send(HttpMethod.Post, "/api/v1/paddock-assignments", Moving(South, (Loose, null))));
        Assert.Equal(HttpStatusCode.NotFound, await Send(HttpMethod.Post, "/api/v1/paddock-assignments/end", $$"""{"assignmentIds":[{{FirstInNorth}}]}"""));
        Assert.Equal(HttpStatusCode.NotFound, await Send(HttpMethod.Post, $"/api/v1/paddock-assignments/{FirstInNorth}/end", "{}"));
        Assert.Equal(HttpStatusCode.OK, await Send(HttpMethod.Get, "/api/v1/paddocks"));
        Assert.Equal(HttpStatusCode.OK, await Send(HttpMethod.Get, $"/api/v1/paddocks/{North}"));
        var capabilities = JsonDocument.Parse(
            await client.GetStringAsync(new Uri("/api/v1/capabilities", UriKind.Relative), Token)).RootElement;
        Assert.False(capabilities.GetProperty("paddockWrites").GetBoolean());
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task AWritableServerSaysSo() =>
        Assert.True((await GetAsync("/api/v1/capabilities")).GetProperty("paddockWrites").GetBoolean());
}
