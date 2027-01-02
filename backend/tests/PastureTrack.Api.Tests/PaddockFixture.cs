using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>
/// Each test has its own database: paddocks "North", with LV-1 and LV-2 in it, and the empty "South";
/// LV-3 with no paddock; and the archived LV-9 with its ended history.
/// </summary>
public abstract class PaddockFixture : IAsyncLifetime
{
    protected static readonly DateTime Start = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Latitude, then longitude.</summary>
    protected const string Square = "[[-36.70,144.20],[-36.70,144.21],[-36.71,144.21],[-36.71,144.20]]";

    private readonly ApiFactory _factory = new();
    private WebApplicationFactory<Program> _host = null!;

    internal ManualTimeProvider Clock { get; } = new(Start);

    protected HttpClient Client { get; private set; } = null!;

    protected long North { get; private set; }

    protected long South { get; private set; }

    protected long First { get; private set; }

    protected long Second { get; private set; }

    protected long Loose { get; private set; }

    protected long Gone { get; private set; }

    /// <summary>LV-1's open assignment to North.</summary>
    protected long FirstInNorth { get; private set; }

    protected long SecondInNorth { get; private set; }

    protected string DatabasePath => _factory.DatabasePath;

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<TimeProvider>(Clock)));
        Client = _host.CreateClient();
        await using var context = Context();
        await context.Database.MigrateAsync(Token);
        var farm = new Farm("Test Farm", "Australia/Melbourne", "test");
        context.Add(farm);
        await context.SaveChangesAsync(Token);

        GeoCoordinate[] square = [new(-36.8, 144.2), new(-36.8, 144.21), new(-36.81, 144.21), new(-36.81, 144.2)];
        var north = new Paddock(farm.Id, "North", square);
        var south = new Paddock(farm.Id, "South", square);
        Domain.Livestock Animal(string id) => new(farm.Id, id, LivestockType.Cattle, null);
        var animals = new[] { Animal("LV-1"), Animal("LV-2"), Animal("LV-3"), Animal("LV-9") };
        animals[3].Archive(Start.AddDays(-10));
        context.AddRange(north, south);
        context.AddRange(animals);
        await context.SaveChangesAsync(Token);
        (North, South) = (north.Id, south.Id);
        (First, Second, Loose, Gone) = (animals[0].Id, animals[1].Id, animals[2].Id, animals[3].Id);

        var past = new PaddockAssignment(North, Gone, Start.AddDays(-30));
        past.End(Start.AddDays(-10));
        var first = new PaddockAssignment(North, First, Start.AddDays(-7));
        var second = new PaddockAssignment(North, Second, Start.AddDays(-7));
        context.AddRange(past, first, second);
        animals[0].ApplyLocation(new GeoCoordinate(-36.805, 144.205), Start.AddMinutes(-1), farm.NextLiveRevision());
        await context.SaveChangesAsync(Token);
        (FirstInNorth, SecondInNorth) = (first.Id, second.Id);
    }

    public ValueTask DisposeAsync()
    {
        _host.Dispose();
        _factory.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    internal PastureTrackDbContext Context()
    {
        var options = new DbContextOptionsBuilder<PastureTrackDbContext>();
        options.UsePastureTrackSqlite(_factory.DatabasePath);
        return new PastureTrackDbContext(options.Options);
    }

    protected WebApplicationFactory<Program> Host => _host;

    protected async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? json = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await Client.SendAsync(request, Token);
    }

    protected Task<HttpResponseMessage> PostAsync(string path, string json) => SendAsync(HttpMethod.Post, path, json);

    protected async Task<JsonElement> GetAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonAsync(response);
    }

    protected static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token)).RootElement.Clone();

    protected static async Task<JsonElement> ProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string type)
    {
        var body = await JsonAsync(response);
        Assert.Equal((status, type), (response.StatusCode, body.GetProperty("type").GetString()));
        return body;
    }

    /// <summary>Everything a write here may touch, for "nothing changed".</summary>
    protected async Task<string> EverythingAsync()
    {
        await using var context = Context();
        var paddocks = await context.Paddocks.OrderBy(p => p.Id)
            .Select(p => $"{p.Id}:{p.Name}:{p.BoundaryJson}:{p.Version}:{p.RetiredAt}").ToListAsync(Token);
        var assignments = await context.PaddockAssignments.OrderBy(a => a.Id)
            .Select(a => $"{a.Id}:{a.LivestockId}:{a.PaddockId}:{a.StartedAt:O}:{a.EndedAt:O}").ToListAsync(Token);
        var animals = await context.Livestock.OrderBy(a => a.Id)
            .Select(a => $"{a.Id}:{a.LiveRevision}:{a.LastLatitude}:{a.Version}:{a.ArchivedAt}").ToListAsync(Token);
        var farm = await context.Farms.SingleAsync(Token);
        return string.Join('\n', paddocks.Concat(assignments).Concat(animals).Append($"{farm.LiveRevision}"));
    }

    protected async Task<long> RevisionAsync()
    {
        await using var context = Context();
        return (await context.Farms.SingleAsync(Token)).LiveRevision;
    }

    protected async Task SqlAsync(string sql)
    {
        await using var context = Context();
        await context.Database.ExecuteSqlRawAsync(sql, Token);
    }

    /// <summary>Starts the requests as nearly together as can be.</summary>
    protected static async Task<HttpResponseMessage[]> TogetherAsync(params Func<Task<HttpResponseMessage>>[] senders)
    {
        using var barrier = new Barrier(senders.Length);
        return await Task.WhenAll(senders.Select(send => Task.Run(
            async () =>
            {
                barrier.SignalAndWait(Token);
                return await send();
            }, Token)));
    }

    protected static string Paddock(string name, string corners, int? version = null)
    {
        var boundary = string.Join(',', JsonSerializer.Deserialize<double[][]>(corners)!.Select(c =>
            FormattableString.Invariant($"{{\"latitude\":{c[0]},\"longitude\":{c[1]}}}")));
        var tail = version is null ? "" : $",\"version\":{version}";
        return $"{{\"name\":{JsonSerializer.Serialize(name)},\"boundary\":[{boundary}]{tail}}}";
    }

    protected static string Moving(long paddock, params (long Animal, long? Expected)[] moves) =>
        $"{{\"paddockId\":{paddock},\"animals\":[{string.Join(',', moves.Select(m =>
            $"{{\"livestockId\":{m.Animal},\"expectedAssignmentId\":{(m.Expected is { } e ? e.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null")}}}"))}]}}";

    protected Task<HttpResponseMessage> AssignAsync(long paddock, params (long Animal, long? Expected)[] moves) =>
        PostAsync("/api/v1/paddock-assignments", Moving(paddock, moves));
}
