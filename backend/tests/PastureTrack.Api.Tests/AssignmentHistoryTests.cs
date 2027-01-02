using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Features.Assignments;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// AC-023.1 to AC-023.5. Animal A wore collar X from 08:00 to 12:00, animal B has worn X since 13:00,
/// A wore Y from 14:00 to 15:00 and X's neighbours have no history at all.
/// </summary>
public sealed class AssignmentHistoryTests : IAsyncLifetime
{
    private const string Collection = "/api/v1/device-assignments";
    private static readonly DateTime Day = new(2030, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory = new();
    private WebApplicationFactory<Program> _host = null!;
    private HttpClient _client = null!;

    private long _a;
    private long _b;
    private long _unworn;
    private long _x;
    private long _y;
    private long _unused;
    private long[] _ids = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = _factory.WithWebHostBuilder(_ => { });
        _client = _host.CreateClient();
        await using var context = Context();
        await context.Database.MigrateAsync(Token);
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);

        Domain.Livestock[] animals =
        [
            new(farm.Id, "LV-0001", LivestockType.Cattle, "Willow"),
            new(farm.Id, "LV-0002", LivestockType.Sheep),
            new(farm.Id, "LV-0003", LivestockType.Sheep),
        ];
        Device[] collars = [new(farm.Id, "COL-X", "Red strap"), new(farm.Id, "COL-Y"), new(farm.Id, "COL-Z")];
        context.AddRange(animals);
        context.AddRange(collars);
        await context.SaveChangesAsync(Token);
        (_a, _b, _unworn) = (animals[0].Id, animals[1].Id, animals[2].Id);
        (_x, _y, _unused) = (collars[0].Id, collars[1].Id, collars[2].Id);

        DeviceAssignment[] periods =
        [
            Period(_x, _a, 8, 12),
            Period(_x, _b, 13, null),
            Period(_y, _a, 14, 15),
        ];
        foreach (var period in periods)
        {
            context.Add(period);
            await context.SaveChangesAsync(Token);
        }

        _ids = [.. periods.Select(p => p.Id)];
    }

    public ValueTask DisposeAsync()
    {
        _host.Dispose();
        _factory.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    [Trait("Rule", "BR-003")]
    public async Task AC023_1_And_2_AnAnimalSeesEachCollarItWoreNewestFirst()
    {
        var history = await HistoryAsync($"livestockId={_a}");

        Assert.Equal((_a, "LV-0001", "Willow", null),
            (history.Subject.Id, history.Subject.Identifier, history.Subject.Name, history.Subject.ArchivedAt));
        Assert.Equal("Australia/Melbourne", history.TimeZone);
        Assert.Equal((2, 1, 25), (history.TotalCount, history.Page, history.PageSize));
        Assert.Equal([_ids[2], _ids[0]], history.Items.Select(i => i.Id));
        Assert.Equal(
            new AssignmentHistoryItem(_ids[0], _a, "LV-0001", "Willow", _x, "COL-X", "Red strap",
                Day.AddHours(8), Day.AddHours(12)),
            history.Items[1]);
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    [Trait("Rule", "BR-012")]
    public async Task AC023_1_And_2_ACollarSeesEachAnimalThatWoreItAndWhichIsCurrent()
    {
        var response = await _client.GetAsync($"{Collection}?deviceId={_x}", Token);
        var text = await response.Content.ReadAsStringAsync(Token);
        var history = JsonSerializer.Deserialize<AssignmentHistoryResponse>(text, JsonSerializerOptions.Web)!;

        Assert.Equal((_x, "COL-X", "Red strap"),
            (history.Subject.Id, history.Subject.Identifier, history.Subject.Name));
        Assert.Equal(["LV-0002", "LV-0001"], history.Items.Select(i => i.LivestockIdentifier));
        Assert.Null(history.Items[0].EndedAt);
        // UTC on the wire, whatever the farm's zone is.
        Assert.Contains("\"startedAt\":\"2030-03-01T13:00:00Z\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC023_HistoryRemainsAfterTheAnimalIsArchived()
    {
        await using (var context = Context())
        {
            var animal = await context.Livestock.SingleAsync(a => a.Id == _a, Token);
            animal.Archive(Day.AddHours(20));
            await context.SaveChangesAsync(Token);
        }

        var history = await HistoryAsync($"livestockId={_a}");

        Assert.Equal(Day.AddHours(20), history.Subject.ArchivedAt);
        Assert.Equal(2, history.TotalCount);
    }

    [Fact]
    public async Task AC023_AReassignmentIsASeparateEntry()
    {
        await using (var context = Context())
        {
            context.Add(Period(_y, _a, 16, null));
            await context.SaveChangesAsync(Token);
        }

        var history = await HistoryAsync($"deviceId={_y}");

        Assert.Equal([Day.AddHours(16), Day.AddHours(14)], history.Items.Select(i => i.StartedAt));
    }

    [Fact]
    public async Task AC023_5_NoHistoryIsAnEmptyAnswer()
    {
        foreach (var query in new[] { $"livestockId={_unworn}", $"deviceId={_unused}" })
        {
            var history = await HistoryAsync(query);

            Assert.Equal((0, 0), (history.TotalCount, history.Items.Count));
        }
    }

    [Fact]
    public async Task PagesThroughTheHistoryInAStableOrder()
    {
        await using (var context = Context())
        {
            // Imported rows that start together are still ordered, by key.
            var first = Period(_unused, _unworn, 1, 2);
            context.Add(first);
            await context.SaveChangesAsync(Token);
            context.Add(Period(_unused, _unworn, 1, 2));
            await context.SaveChangesAsync(Token);
        }

        var pages = new List<AssignmentHistoryResponse>();
        foreach (var page in new[] { 1, 2, 3 })
        {
            pages.Add(await HistoryAsync($"deviceId={_unused}&pageSize=1&page={page}"));
        }

        Assert.All(pages, p => Assert.Equal(2, p.TotalCount));
        var ids = pages.SelectMany(p => p.Items).Select(i => i.Id).ToList();
        Assert.Equal(ids.OrderDescending(), ids);
        Assert.Equal(2, ids.Count);
        Assert.Empty(pages[2].Items);
    }

    [Theory]
    [InlineData("", "livestockId")]
    [InlineData("livestockId=1&deviceId=1", "livestockId")]
    [InlineData("livestockId=0", "livestockId")]
    [InlineData("deviceId=abc", "deviceId")]
    [InlineData("deviceId=1&page=0", "page")]
    [InlineData("deviceId=1&pageSize=101", "pageSize")]
    public async Task AnInvalidQueryNamesItsField(string query, string field)
    {
        var response = await _client.GetAsync($"{Collection}?{query}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Token));
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Theory]
    [InlineData("livestockId=999", ProblemTypes.LivestockNotFound)]
    [InlineData("deviceId=999", ProblemTypes.DeviceNotFound)]
    public async Task AnUnknownRecordIsA404ThatSaysWhich(string query, string type)
    {
        var response = await _client.GetAsync($"{Collection}?{query}", Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(type, problem.GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("Production", "true")] // the usual deployed setting
    [InlineData("Development", "true")]
    public async Task AReadOnlyServerStillShowsHistory(string environment, string readOnly)
    {
        using var host = _factory.WithWebHostBuilder(
            builder => builder.UseEnvironment(environment).UseSetting("ReadOnly:Enabled", readOnly));
        using var client = host.CreateClient();

        using var response = await client.GetAsync($"{Collection}?deviceId={_x}", Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task AC023_4_HistoryCannotBeEditedOrDeleted(string method)
    {
        var before = await HistoryAsync($"livestockId={_a}");
        var id = _ids[0].ToString(CultureInfo.InvariantCulture);

        foreach (var path in new[] { Collection, $"{Collection}/{id}" })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            using var response = await _client.SendAsync(request, Token);

            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        }

        Assert.Equal(before.Items, (await HistoryAsync($"livestockId={_a}")).Items);
    }

    private static DeviceAssignment Period(long device, long animal, int from, int? to)
    {
        var period = new DeviceAssignment(device, animal, Day.AddHours(from));
        if (to is { } end)
        {
            period.End(Day.AddHours(end));
        }

        return period;
    }

    private async Task<AssignmentHistoryResponse> HistoryAsync(string query)
    {
        using var response = await _client.GetAsync($"{Collection}?{query}", Token);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<AssignmentHistoryResponse>(
            await response.Content.ReadAsStringAsync(Token), JsonSerializerOptions.Web)!;
    }

    private PastureTrackDbContext Context() =>
        new(new DbContextOptionsBuilder<PastureTrackDbContext>()
            .UseSqlite($"Data Source={_factory.DatabasePath};Foreign Keys=True;Pooling=False").Options);
}
