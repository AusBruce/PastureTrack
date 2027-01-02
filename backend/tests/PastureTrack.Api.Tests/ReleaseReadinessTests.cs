using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace PastureTrack.Api.Tests;

/// <summary>What a deployment relies on: readiness, the demonstration database and the start-up log.</summary>
public sealed class ReleaseReadinessTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static WebApplicationFactory<Program> Production(
        ApiFactory factory, CapturingLoggerProvider logs, bool initialiseDemo) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Database:InitialiseDemo", initialiseDemo ? "true" : "false");
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
        });

    [Fact]
    public async Task A_server_without_a_database_is_alive_but_not_ready_and_creates_nothing()
    {
        await using var factory = new ApiFactory();
        var logs = new CapturingLoggerProvider();
        using var host = Production(factory, logs, initialiseDemo: false);
        using var client = host.CreateClient();

        using var alive = await client.GetAsync(new Uri("/health", UriKind.Relative), Token);
        using var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        // The response says only that; the reason, with its path, is for the log.
        Assert.Equal("Unhealthy", await ready.Content.ReadAsStringAsync(Token));
        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Error
            && e.Message.Contains("There is no database", StringComparison.Ordinal));
        Assert.False(File.Exists(factory.DatabasePath));
    }

    [Fact]
    public async Task A_demonstration_creates_its_farm_once_and_keeps_it_on_the_next_start()
    {
        await using var factory = new ApiFactory();
        var logs = new CapturingLoggerProvider();

        async Task<(HttpStatusCode Ready, string DataSet)> StartAsync()
        {
            using var host = Production(factory, logs, initialiseDemo: true);
            using var client = host.CreateClient();
            using var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Token);
            var map = await client.GetFromJsonAsync<JsonElement>("/api/v1/map/positions", Token);
            Assert.True(map.GetProperty("activeAnimals").GetInt32() >= 500);
            return (ready.StatusCode, map.GetProperty("dataSetId").GetString()!);
        }

        var first = await StartAsync();
        var second = await StartAsync();

        Assert.Equal(HttpStatusCode.OK, first.Ready);
        // The same data set: the second start neither recreated nor reseeded it.
        Assert.Equal(first, second);
        Assert.Single(logs.Entries, e => e.Message.StartsWith("The database was empty", StringComparison.Ordinal));
        Assert.Equal(2, logs.Entries.Count(e => e.Message.Contains("starting in Production; read-only: True",
            StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_refused_change_and_an_unknown_address_do_not_show_internals()
    {
        await using var factory = new ApiFactory();
        var logs = new CapturingLoggerProvider();
        using var host = Production(factory, logs, initialiseDemo: true);
        using var client = host.CreateClient();

        using var refused = await client.PostAsJsonAsync("/api/v1/devices", new { identifier = "X" }, Token);
        using var missing = await client.GetAsync(new Uri("/api/v1/livestock/999999", UriKind.Relative), Token);

        foreach (var response in new[] { refused, missing })
        {
            var body = await response.Content.ReadAsStringAsync(Token);
            Assert.Contains("\"traceId\"", body, StringComparison.Ordinal);
            Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
            Assert.DoesNotContain(" at PastureTrack", body, StringComparison.Ordinal);
            Assert.DoesNotContain(factory.DatabasePath, body, StringComparison.Ordinal);
        }
    }
}
