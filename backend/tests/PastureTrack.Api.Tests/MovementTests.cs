using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PastureTrack.Api.Features.Movements;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>AC-015.1 to AC-015.5: one animal's tracks across collars, gaps and clock changes.</summary>
public sealed class MovementHistoryTests : LivestockApiFixture
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private long _farm;
    private long _animal;
    private long _other;
    private long _first;
    private long _second;

    protected override async Task ArrangeAsync()
    {
        await using var context = Context();
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync();
        var animal = new Domain.Livestock(farm.Id, "LV-1", LivestockType.Cattle, "Willow");
        var other = new Domain.Livestock(farm.Id, "LV-2", LivestockType.Sheep);
        Device[] collars = [new(farm.Id, "COL-1"), new(farm.Id, "COL-2")];
        context.AddRange(animal, other);
        context.AddRange(collars);
        await context.SaveChangesAsync();
        (_farm, _animal, _other, _first, _second) = (farm.Id, animal.Id, other.Id, collars[0].Id, collars[1].Id);
    }

    private static DateTime Utc(int month, int day, int hour, int minute, int second = 0) =>
        new(2027, month, day, hour, minute, second, DateTimeKind.Utc);

    private async Task AddAsync(params object[] entities)
    {
        await using var context = Context();
        context.AddRange(entities);
        await context.SaveChangesAsync(Token);
    }

    private DeviceAssignment Wears(long collar, DateTime from, DateTime? to = null, long? animal = null)
    {
        var assignment = new DeviceAssignment(collar, animal ?? _animal, from);
        if (to is { } end)
        {
            assignment.End(end);
        }

        return assignment;
    }

    private Telemetry Reading(long collar, DateTime at, long? animal = null, double latitude = -36.7) =>
        new(collar, animal ?? _animal, new GeoCoordinate(latitude, 144.2), 80, at, at);

    private async Task<MovementHistoryResponse> HistoryAsync(string query = "", long? animal = null)
    {
        var response = await Client.GetAsync($"/api/v1/livestock/{animal ?? _animal}/movements?{query}", Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MovementHistoryResponse>(Token))!;
    }

    // Local 1 January 2027 in Melbourne is UTC+11, so 10:00 local is 31 December 23:00 UTC.
    private const string NewYear = "from=2027-01-01T00:00&to=2027-01-01T23:59";

    [Fact]
    public async Task ReturnsOnlyThisAnimalsReadingsOldestFirstWhateverOrderTheyArrived()
    {
        await AddAsync(
            Wears(_first, Utc(1, 1, 0, 0).AddDays(-10)),
            Wears(_second, Utc(1, 1, 0, 0).AddDays(-10), animal: _other),
            Reading(_first, Utc(1, 1, 0, 2)), Reading(_first, Utc(1, 1, 0, 0)), Reading(_first, Utc(1, 1, 0, 1)),
            Reading(_second, Utc(1, 1, 0, 1), _other));

        var history = await HistoryAsync(NewYear);

        Assert.Equal([Utc(1, 1, 0, 0), Utc(1, 1, 0, 1), Utc(1, 1, 0, 2)], history.Points.Select(p => p.RecordedAt));
        Assert.Equal((3, "LV-1", "Willow", "Australia/Melbourne", 10),
            (history.TotalCount, history.Subject.Identifier, history.Subject.Name, history.TimeZone, history.GapMinutes));
        Assert.Equal((Utc(12, 31, 13, 0).AddYears(-1), Utc(1, 1, 12, 59)), (history.From, history.To));
        Assert.All(history.Points, p => Assert.Equal((_first, "COL-1", (string?)null), (p.DeviceId, p.DeviceIdentifier, p.Break)));
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public async Task ATrackBreaksAfterASilenceAndAtEveryChangeOfAssignment()
    {
        await AddAsync(
            Wears(_first, Utc(1, 1, 0, 0), Utc(1, 1, 1, 0)),
            Wears(_second, Utc(1, 1, 1, 0), Utc(1, 1, 1, 2)),
            Wears(_second, Utc(1, 1, 1, 3)), // the same collar taken off and put back
            Reading(_first, Utc(1, 1, 0, 0)),
            Reading(_first, Utc(1, 1, 0, 10)), // exactly the threshold: still joined
            Reading(_first, Utc(1, 1, 0, 20, 1)), // one second over
            Reading(_second, Utc(1, 1, 1, 0)),
            Reading(_second, Utc(1, 1, 1, 1)),
            Reading(_second, Utc(1, 1, 1, 4)));

        var history = await HistoryAsync(NewYear);

        Assert.Equal([null, null, "Gap", "CollarChange", null, "CollarChange"], history.Points.Select(p => p.Break));
    }

    [Fact]
    public async Task PagesWithoutLosingAPointOrABreak()
    {
        await AddAsync(
            Wears(_first, Utc(1, 1, 0, 0)),
            Reading(_first, Utc(1, 1, 0, 0)), Reading(_first, Utc(1, 1, 0, 30)), Reading(_first, Utc(1, 1, 1, 0)),
            Reading(_first, Utc(1, 1, 1, 1)), Reading(_first, Utc(1, 1, 1, 2)));
        var all = await HistoryAsync(NewYear);

        var pages = new List<MovementPoint>();
        for (var page = 1; page <= 3; page++)
        {
            var part = await HistoryAsync($"{NewYear}&pageSize=2&page={page}");
            Assert.Equal((5, page, 2), (part.TotalCount, part.Page, part.PageSize));
            pages.AddRange(part.Points);
        }

        Assert.Equal(all.Points, pages);
        Assert.Empty((await HistoryAsync($"{NewYear}&pageSize=2&page=4")).Points);
    }

    [Fact]
    public async Task TheRangeIncludesItsEndsToThePrecisionGiven()
    {
        await AddAsync(
            Wears(_first, Utc(1, 1, 0, 0).AddDays(-1)),
            Reading(_first, Utc(12, 31, 22, 59, 59).AddYears(-1)),
            Reading(_first, Utc(12, 31, 23, 0).AddYears(-1)),
            Reading(_first, Utc(1, 1, 0, 0, 59)),
            Reading(_first, Utc(1, 1, 0, 1)));

        var history = await HistoryAsync("from=2027-01-01T10:00&to=2027-01-01T11:00");

        Assert.Equal(2, history.Points.Count);
        Assert.Equal(("2027-01-01T10:00", "2027-01-01T11:00"), (history.FromLocal, history.ToLocal));
        Assert.Single((await HistoryAsync("from=2027-01-01T11:00:59&to=2027-01-01T11:00:59")).Points);
    }

    /// <summary>
    /// Melbourne puts clocks back at 03:00 on 4 April 2027 and forward at 02:00 on 3 October 2027.
    /// </summary>
    [Theory]
    [InlineData("from=2027-04-04T02:30&to=2027-04-04T02:30", "2027-04-03T15:30Z", "2027-04-03T16:30Z")]
    [InlineData("from=2027-04-04T01:00&to=2027-04-04T04:00", "2027-04-03T14:00Z", "2027-04-03T18:00Z")]
    [InlineData("from=2027-10-03T02:30&to=2027-10-03T03:30", "2027-10-02T16:00Z", "2027-10-02T16:30Z")]
    [InlineData("from=2027-10-03T01:00&to=2027-10-03T02:15", "2027-10-02T15:00Z", "2027-10-02T16:00Z")]
    [Trait("Rule", "BR-012")]
    public async Task ARepeatedHourIsCoveredAndASkippedTimeMeansTheJump(string query, string from, string to)
    {
        var history = await HistoryAsync(query);

        var parse = (string text) => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;
        Assert.Equal((parse(from), parse(to)), (history.From, history.To));
    }

    [Fact]
    public async Task WithoutARangeItIsTheLastDay()
    {
        await AddAsync(Wears(_first, Now.AddDays(-3)), Reading(_first, Now.AddHours(-25)),
            Reading(_first, Now.AddHours(-24)), Reading(_first, Now));

        var history = await HistoryAsync();

        Assert.Equal((Now.AddHours(-24), Now), (history.From, history.To));
        Assert.Equal([Now.AddHours(-24), Now], history.Points.Select(p => p.RecordedAt));
        Assert.Equal((5000, 1), (history.PageSize, history.Page));
    }

    [Fact]
    public async Task AnEmptyRangeAndAnArchivedAnimalAreBothAnswered()
    {
        await using (var context = Context())
        {
            var archived = context.Livestock.Single(l => l.Id == _animal);
            context.AddRange(Wears(_first, Utc(1, 1, 0, 0), Utc(1, 1, 2, 0)), Reading(_first, Utc(1, 1, 1, 0)));
            archived.Archive(Utc(1, 1, 2, 0));
            await context.SaveChangesAsync(Token);
        }

        var history = await HistoryAsync(NewYear);
        var empty = await HistoryAsync(NewYear, _other);

        Assert.Equal((Utc(1, 1, 2, 0), 1), (history.Subject.ArchivedAt, history.Points.Count));
        Assert.Equal((0, 0), (empty.TotalCount, empty.Points.Count));
    }

    [Fact]
    public async Task TheRangeAnswerCanBeAskedForAgainExactlyByItsInstants()
    {
        // The default range ends now, so its ends fall within a minute and within a second.
        var start = DateTime.UtcNow.AddDays(-1);
        await AddAsync(
            Wears(_first, start.AddDays(-1)),
            Reading(_first, start.AddMilliseconds(-1)), // just before the range: never to appear
            Reading(_first, start.AddHours(1)), Reading(_first, start.AddHours(2)), Reading(_first, start.AddHours(3)));
        var first = await HistoryAsync("pageSize=2");

        var second = await HistoryAsync($"pageSize=2&page=2&from={first.From:O}&to={first.To:O}");

        Assert.Equal((first.From, first.To, first.TotalCount), (second.From, second.To, second.TotalCount));
        Assert.Empty(first.Points.Select(p => p.RecordedAt).Intersect(second.Points.Select(p => p.RecordedAt)));
    }

    [Fact]
    public async Task InstantsInTheRepeatedHourAreNotWidened()
    {
        // Melbourne shows 02:30 twice on 4 April 2027: at 15:30 and again at 16:30 UTC on the 3rd.
        await AddAsync(Wears(_first, Utc(4, 1, 0, 0)), Reading(_first, Utc(4, 3, 15, 30)), Reading(_first, Utc(4, 3, 16, 30)));

        var history = await HistoryAsync("from=2027-04-03T16:00:00Z&to=2027-04-03T17:00:00Z");

        Assert.Equal([Utc(4, 3, 16, 30)], history.Points.Select(p => p.RecordedAt));
    }

    [Theory]
    [InlineData("from=2027-01-02T00:00:00Z&to=2027-01-01T00:00:00Z", "to")]
    [InlineData("from=2027-01-01T00:00:00Z&to=2027-03-01T00:00:00Z", "to")]
    [InlineData("from=2027-01-02T00:00&to=2027-01-01T00:00", "to")]
    [InlineData("from=2027-01-01T00:00&to=2027-02-01T00:01", "to")]
    [InlineData("from=2020-01-01T00:00", null)]
    [InlineData("from=yesterday", "from")]
    [InlineData("from=2027-01-01T00:00Z", "from")]
    [InlineData("to=2027-01-01", "to")]
    [InlineData("to=9999-12-31T23:59", "to")]
    [InlineData("page=0", "page")]
    [InlineData("pageSize=5001", "pageSize")]
    public async Task ARequestThatCannotBeHonouredIsA400NotATruncatedAnswer(string query, string? field)
    {
        var response = await Client.GetAsync($"/api/v1/livestock/{_animal}/movements?{query}", Token);

        if (field is null)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return;
        }

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task AMonthAcrossAClockChangeIsAllowed() =>
        Assert.Equal(0, (await HistoryAsync("from=2027-03-10T00:00&to=2027-04-10T00:00")).TotalCount);

    [Fact]
    public async Task AnUnknownAnimalIsA404() =>
        Assert.Equal(HttpStatusCode.NotFound,
            (await Client.GetAsync("/api/v1/livestock/999/movements", Token)).StatusCode);
}
