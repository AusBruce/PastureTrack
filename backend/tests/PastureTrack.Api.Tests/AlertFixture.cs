using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>The telemetry fixture's two penned, collared animals, with what alert tests need.</summary>
public abstract class AlertFixture : TelemetryFixture
{
    internal const double Inside = -37.005;
    internal const double Outside = -37.02;

    internal AlertMonitor Monitor => Host.Services.GetRequiredService<AlertMonitor>();

    /// <summary>COL-A reports from the latitude, a minute after whatever came before.</summary>
    internal async Task ReportAsync(double latitude, string collar = "COL-A", double battery = 60)
    {
        Clock.Now = Clock.Now.AddMinutes(1);
        Assert.Equal(1, (await IngestAsync(Reading(collar, Clock.Now, latitude, battery: battery))).Accepted);
    }

    internal async Task<List<Alert>> AlertsAsync(AlertType? type = null)
    {
        await using var context = Context();
        return await context.Alerts.Where(a => type == null || a.Type == type).OrderBy(a => a.Id).ToListAsync(Token);
    }

    /// <summary>The kinds of the active alerts, each with whom it is about.</summary>
    internal async Task<(AlertType, long)[]> ActiveAsync() =>
        [.. (await AlertsAsync()).Where(a => a.ResolvedAt is null)
            .Select(a => (a.Type, (a.LivestockId ?? a.DeviceId)!.Value))
            .Order()];

    internal async Task<long> PaddockIdAsync(string name = "North")
    {
        await using var context = Context();
        return await context.Paddocks.Where(p => p.Name == name).Select(p => p.Id).SingleAsync(Token);
    }

    internal async Task<long> AddPaddockAsync(string name, double south, double north)
    {
        await using var context = Context();
        var paddock = new Paddock(
            await context.Farms.Select(f => f.Id).SingleAsync(Token), name,
            [new(north, 145), new(north, 145.01), new(south, 145.01), new(south, 145)]);
        context.Add(paddock);
        await context.SaveChangesAsync(Token);
        return paddock.Id;
    }

    internal async Task<long?> PlacementAsync(long animal)
    {
        await using var context = Context();
        return await context.PaddockAssignments.Where(a => a.LivestockId == animal && a.EndedAt == null)
            .Select(a => (long?)a.Id).SingleOrDefaultAsync(Token);
    }

    internal async Task<HttpResponseMessage> MoveAsync(long animal, long paddock) =>
        await Client.PostAsJsonAsync("/api/v1/paddock-assignments", new
        {
            paddockId = paddock,
            animals = new[] { new { livestockId = animal, expectedAssignmentId = await PlacementAsync(animal) } },
        }, Token);

    internal async Task<HttpResponseMessage> RedrawAsync(double south, double north, string name = "North")
    {
        var id = await PaddockIdAsync();
        await using var context = Context();
        var version = await context.Paddocks.Where(p => p.Id == id).Select(p => p.Version).SingleAsync(Token);
        return await Client.PutAsJsonAsync($"/api/v1/paddocks/{id}", new
        {
            name,
            version,
            boundary = new[]
            {
                new { latitude = north, longitude = 145.0 }, new { latitude = north, longitude = 145.01 },
                new { latitude = south, longitude = 145.01 }, new { latitude = south, longitude = 145.0 },
            },
        }, Token);
    }

    internal async Task<HttpResponseMessage> SaveThresholdsAsync(object battery, object offline, int version) =>
        await Client.PutAsJsonAsync("/api/v1/settings/thresholds",
            new { lowBatteryPercent = battery, offlineMinutes = offline, version }, Token);

    internal async Task<JsonElement> GetJsonAsync(string path) =>
        await Client.GetFromJsonAsync<JsonElement>(path, Token);

    internal Task<HttpResponseMessage> AcknowledgeAsync(long id) =>
        Client.PostAsJsonAsync($"/api/v1/alerts/{id}/acknowledge", new { }, Token);

    internal static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.Equal((status, type), (response.StatusCode, body.GetProperty("type").GetString()));
    }
}
