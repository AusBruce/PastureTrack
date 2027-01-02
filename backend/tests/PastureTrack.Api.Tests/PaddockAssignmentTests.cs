using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Tests;

/// <summary>FR-009: AC-009.1 to AC-009.4.</summary>
public sealed class PaddockAssignmentTests : PaddockFixture
{
    private Task<HttpResponseMessage> EndAsync(params long[] assignments) =>
        PostAsync("/api/v1/paddock-assignments/end", $$"""{"assignmentIds":[{{string.Join(',', assignments)}}]}""");

    private async Task<List<(long Paddock, DateTime From, DateTime? To)>> HistoryAsync(long animal)
    {
        await using var context = Context();
        var rows = await context.PaddockAssignments.Where(a => a.LivestockId == animal)
            .OrderBy(a => a.StartedAt).ToListAsync(Token);
        return [.. rows.Select(a => (a.PaddockId, a.StartedAt, a.EndedAt))];
    }

    private static async Task<(string Reason, long? Animal)[]> RefusalsAsync(HttpResponseMessage response)
    {
        var problem = await ProblemAsync(response, HttpStatusCode.Conflict, ProblemTypes.PaddockAssignmentsRefused);
        return
        [
            .. problem.GetProperty("animals").EnumerateArray().Select(a => (
                a.GetProperty("reason").GetString()!,
                a.GetProperty("livestockId").ValueKind == JsonValueKind.Null
                    ? (long?)null : a.GetProperty("livestockId").GetInt64())),
        ];
    }

    [Fact]
    [Trait("Rule", "BR-005")]
    [Trait("Rule", "BR-012")]
    public async Task AC009_1_And_2_MovesSeveralAnimalsAtOneInstantKeepingHistory()
    {
        var revision = await RevisionAsync();
        await using var before = Context();
        var located = await before.Livestock.SingleAsync(a => a.Id == First, Token);

        using var response = await AssignAsync(South, (First, FirstInNorth), (Second, SecondInNorth), (Loose, null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal(3, body.GetProperty("assigned").GetArrayLength());
        Assert.Equal(0, body.GetProperty("unchanged").GetArrayLength());
        // Half-open: each old one ends exactly as the new one starts.
        Assert.Equal([(North, Start.AddDays(-7), (DateTime?)Start), (South, Start, null)], await HistoryAsync(First));
        Assert.Equal([(North, Start.AddDays(-7), (DateTime?)Start), (South, Start, null)], await HistoryAsync(Second));
        Assert.Equal([(South, Start, (DateTime?)null)], await HistoryAsync(Loose));
        Assert.Equal(revision + 1, await RevisionAsync());
        await using var context = Context();
        var moved = await context.Livestock.SingleAsync(a => a.Id == First, Token);
        Assert.Equal(revision + 1, moved.LiveRevision);
        // Assigning does not move the animal.
        Assert.Equal(
            (located.LastLatitude, located.LastLocationRecordedAt, located.LocationStale, located.Version),
            (moved.LastLatitude, moved.LastLocationRecordedAt, moved.LocationStale, moved.Version));
        Assert.Equal(0, await context.Telemetry.CountAsync(Token));
        var list = await GetAsync("/api/v1/paddocks");
        Assert.Equal([("North", 0), ("South", 3)], list.EnumerateArray()
            .Select(p => (p.GetProperty("name").GetString()!, p.GetProperty("assignedAnimals").GetInt32())));
    }

    [Fact]
    public async Task AnAnimalAlreadyThereIsLeftAloneSoThatARepeatedRequestDoesNoHarm()
    {
        using var first = await AssignAsync(South, (First, FirstInNorth), (Loose, null));
        var after = await EverythingAsync();
        Clock.Now = Start.AddHours(1);

        // The same request again, as after a lost answer: what it expected is no longer so.
        using var again = await AssignAsync(South, (First, FirstInNorth), (Loose, null));

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var body = await JsonAsync(again);
        Assert.Equal(0, body.GetProperty("assigned").GetArrayLength());
        Assert.Equal([First, Loose], body.GetProperty("unchanged").EnumerateArray().Select(a => a.GetInt64()));
        Assert.Equal(after, await EverythingAsync());
    }

    [Fact]
    public async Task AMixOfMovingAndStayingWritesOnlyTheMoves()
    {
        using var response = await AssignAsync(North, (First, FirstInNorth), (Loose, null));

        var body = await JsonAsync(response);
        Assert.Equal(1, body.GetProperty("assigned").GetArrayLength());
        Assert.Equal([First], body.GetProperty("unchanged").EnumerateArray().Select(a => a.GetInt64()));
        Assert.Single(await HistoryAsync(First));
    }

    [Fact]
    public async Task OneBadEntryStopsTheWholeRequestAndNamesEveryProblem()
    {
        var before = await EverythingAsync();

        using var response = await AssignAsync(
            South, (First, FirstInNorth), (Second, null), (Loose, 999), (Gone, null), (888, null));

        Assert.Equal(
            [("Changed", Second), ("Changed", Loose), ("Archived", Gone), ("NotFound", (long?)888)],
            await RefusalsAsync(response));
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task UnknownAndMalformedRequestsAreRefused()
    {
        var before = await EverythingAsync();

        using var unknown = await AssignAsync(999, (First, FirstInNorth));
        await ProblemAsync(unknown, HttpStatusCode.NotFound, ProblemTypes.PaddockNotFound);

        var many = string.Join(',', Enumerable.Range(1, 501).Select(i => $$"""{"livestockId":{{i}}}"""));
        foreach (var body in new[]
        {
            """{}""",
            $$"""{"paddockId":{{South}},"animals":[]}""",
            $$"""{"paddockId":{{South}},"animals":[null]}""",
            $$"""{"paddockId":{{South}},"animals":[{"livestockId":{{First}}},{"livestockId":{{First}}}]}""",
            $$"""{"paddockId":{{South}},"animals":[{{many}}]}""",
            "nonsense",
        })
        {
            using var response = await PostAsync("/api/v1/paddock-assignments", body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using var none = await EndAsync();
        using var twice = await EndAsync(FirstInNorth, FirstInNorth);
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData(0)] // the instant the current assignment started: a period of no length
    [InlineData(-1)]
    public async Task AClockBehindTheHistoryMovesNothing(int seconds)
    {
        Clock.Now = Start.AddDays(-7).AddSeconds(seconds);
        var before = await EverythingAsync();

        using var moved = await AssignAsync(South, (First, FirstInNorth));
        using var ended = await EndAsync(FirstInNorth);

        await ProblemAsync(moved, HttpStatusCode.Conflict, ProblemTypes.AssignmentTimeConflict);
        await ProblemAsync(ended, HttpStatusCode.Conflict, ProblemTypes.AssignmentTimeConflict);
        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("INSERT ON PaddockAssignments")]
    [InlineData("UPDATE ON Livestock")]
    public async Task AFailurePartWayThroughUndoesEveryMove(string step)
    {
        await SqlAsync($"CREATE TRIGGER fail_step BEFORE {step} BEGIN SELECT RAISE(ABORT, 'test failure'); END;");
        var before = await EverythingAsync();

        using var response = await AssignAsync(South, (First, FirstInNorth), (Second, SecondInNorth), (Loose, null));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("test failure", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task AC009_4_AnAnimalCanBeTakenOutOfItsPaddock()
    {
        var revision = await RevisionAsync();

        using var response = await PostAsync($"/api/v1/paddock-assignments/{FirstInNorth}/end", "{}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Start, (await JsonAsync(response)).GetProperty("endedAt").GetDateTime());
        Assert.Equal([(North, Start.AddDays(-7), (DateTime?)Start)], await HistoryAsync(First));
        Assert.Equal(revision + 1, await RevisionAsync());

        using var again = await PostAsync($"/api/v1/paddock-assignments/{FirstInNorth}/end", "{}");
        using var unknown = await PostAsync("/api/v1/paddock-assignments/999/end", "{}");
        await ProblemAsync(again, HttpStatusCode.Conflict, ProblemTypes.AssignmentEnded);
        await ProblemAsync(unknown, HttpStatusCode.NotFound, ProblemTypes.AssignmentNotFound);
        Assert.Equal(revision + 1, await RevisionAsync());
    }

    [Fact]
    public async Task SeveralAreTakenOutTogetherOrNotAtAll()
    {
        await using (var ended = Context())
        {
            (await ended.PaddockAssignments.SingleAsync(a => a.Id == SecondInNorth, Token)).End(Start.AddDays(-1));
            await ended.SaveChangesAsync(Token);
        }

        var before = await EverythingAsync();

        using var refused = await EndAsync(FirstInNorth, SecondInNorth, 999);

        Assert.Equal([("Ended", Second), ("NotFound", (long?)null)], await RefusalsAsync(refused));
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    [Trait("Rule", "BR-005")]
    public async Task AC009_3_TwoMovesOfOneAnimalAtOnceLeaveOneOpenAssignment()
    {
        using var created = await PostAsync("/api/v1/paddocks", Paddock("East", Square));
        var east = (await JsonAsync(created)).GetProperty("id").GetInt64();
        for (var round = 0; round < 8; round++)
        {
            Clock.Now = Start.AddHours(round + 1);
            long? held;
            long from;
            await using (var context = Context())
            {
                var open = await context.PaddockAssignments
                    .SingleAsync(a => a.LivestockId == First && a.EndedAt == null, Token);
                (held, from) = (open.Id, open.PaddockId);
            }

            var targets = new[] { North, South, east }.Where(p => p != from).ToArray();
            var responses = await TogetherAsync(
                () => AssignAsync(targets[0], (First, held)),
                () => AssignAsync(targets[1], (First, held)));

            var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
            Assert.Equal([("Changed", First)], await RefusalsAsync(Assert.Single(responses, r => r != winner)));
            await using var check = Context();
            Assert.Equal(1, await check.PaddockAssignments.CountAsync(a => a.LivestockId == First && a.EndedAt == null, Token));
        }
    }

    [Fact]
    public async Task MovingAgainstTakingOutLetsExactlyOneTakeEffect()
    {
        for (var round = 0; round < 8; round++)
        {
            Clock.Now = Start.AddHours(round * 2);
            long held;
            await using (var context = Context())
            {
                held = (await context.PaddockAssignments
                    .SingleAsync(a => a.LivestockId == First && a.EndedAt == null, Token)).Id;
            }

            var target = round % 2 == 0 ? South : North;
            var responses = await TogetherAsync(() => AssignAsync(target, (First, held)), () => EndAsync(held));

            var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
            Assert.Equal(HttpStatusCode.Conflict, Assert.Single(responses, r => r != winner).StatusCode);
            // Put it back where the next round can move it.
            if (winner == responses[1])
            {
                Clock.Now = Clock.Now.AddHours(1);
                using var back = await AssignAsync(target, (First, null));
                Assert.Equal(HttpStatusCode.OK, back.StatusCode);
            }
        }
    }

    [Fact]
    [Trait("Rule", "BR-005")]
    public async Task ArchivingAgainstAssigningNeverLeavesAnArchivedAnimalInAPaddock()
    {
        for (var round = 0; round < 8; round++)
        {
            using var registered = await PostAsync("/api/v1/livestock", $$"""{"identifier":"R-{{round}}","type":"Sheep"}""");
            var id = (await JsonAsync(registered)).GetProperty("id").GetInt64();

            var responses = await TogetherAsync(
                () => PostAsync($"/api/v1/livestock/{id}/archive", """{"version":0}"""),
                () => AssignAsync(South, (id, null)));

            await using var context = Context();
            var archived = (await context.Livestock.SingleAsync(a => a.Id == id, Token)).ArchivedAt is not null;
            var open = await context.PaddockAssignments.CountAsync(a => a.LivestockId == id && a.EndedAt == null, Token);
            var winner = Assert.Single(responses, r => r.IsSuccessStatusCode);
            Assert.Equal(HttpStatusCode.Conflict, Assert.Single(responses, r => r != winner).StatusCode);
            Assert.Equal(archived ? 0 : 1, open);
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

            using var response = await AssignAsync(South, (First, FirstInNorth));

            await ProblemAsync(response, HttpStatusCode.ServiceUnavailable, ProblemTypes.DatabaseBusy);
        }

        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task TheListAndTheAnimalSayWhichAssignmentIsCurrent()
    {
        var list = await GetAsync("/api/v1/livestock");
        var detail = await GetAsync($"/api/v1/livestock/{First}");

        Assert.Equal(
            [FirstInNorth, SecondInNorth, null],
            list.GetProperty("items").EnumerateArray().Select(a =>
                a.GetProperty("paddockAssignmentId").ValueKind == JsonValueKind.Null
                    ? (long?)null : a.GetProperty("paddockAssignmentId").GetInt64()));
        Assert.Equal(FirstInNorth, detail.GetProperty("paddock").GetProperty("assignmentId").GetInt64());
    }
}
