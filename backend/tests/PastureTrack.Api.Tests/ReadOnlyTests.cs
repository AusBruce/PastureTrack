using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Simulation;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>The read-only verification matrix of the testing strategy (DA-001, ADR 0008).</summary>
[Trait("Requirement", "DA-001")]
public sealed partial class ReadOnlyTests : AlertFixture
{
    /// <summary>A public demonstration: Production, with nothing said about writing.</summary>
    private WebApplicationFactory<Program> Public(params (string Key, string Value)[] settings) =>
        Host.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteValue();

    /// <summary>Every route of the API, with its method, as the writable application registers them.</summary>
    private List<(HttpMethod Method, string Path)> Routes() =>
    [
        .. from endpoint in Host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
           let path = "/" + RouteValue().Replace(endpoint.RoutePattern.RawText!.Trim('/'), "1")
           where path.StartsWith("/api/v1/", StringComparison.Ordinal)
           from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods
           select (HttpMethod.Parse(method), path),
    ];

    /// <summary>Every row of every table, so that any change at all shows.</summary>
    private async Task<string> EverythingAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        await connection.OpenAsync(Token);
        var tables = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name";
            await using var reader = await command.ExecuteReaderAsync(Token);
            while (await reader.ReadAsync(Token))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var dump = new StringBuilder();
        foreach (var table in tables)
        {
            await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // A table name read from the database itself.
            command.CommandText = $"SELECT * FROM \"{table}\" ORDER BY 1";
#pragma warning restore CA2100
            await using var reader = await command.ExecuteReaderAsync(Token);
            dump.Append('[').Append(table).Append(']');
            while (await reader.ReadAsync(Token))
            {
                for (var column = 0; column < reader.FieldCount; column++)
                {
                    dump.Append(reader.GetValue(column)).Append('|');
                }

                dump.Append('\n');
            }
        }

        return dump.ToString();
    }

    private string DatabasePath
    {
        get
        {
            using var context = Context();
            return new SqliteConnectionStringBuilder(context.Database.GetDbConnection().ConnectionString).DataSource;
        }
    }

    private static async Task RefusedAsync(HttpClient client, HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            // A body the writable server would accept the shape of, so that only the guard can refuse.
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        using var response = await client.SendAsync(request, Token);

        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {path}: {response.StatusCode}");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.Equal(ProblemTypes.ReadOnly, problem.GetProperty("type").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task AC_DA1_3_every_registered_change_operation_is_refused_and_nothing_changes()
    {
        await ReportAsync(Outside, battery: 10); // an open alert, an assignment and a reading to aim at
        var changes = Routes().Where(r => r.Method != HttpMethod.Get).ToList();
        // Guards the enumeration itself: these are the kinds of write the application has.
        foreach (var expected in (string[])[
            "/api/v1/livestock", "/api/v1/livestock/1/archive", "/api/v1/devices/1",
            "/api/v1/device-assignments/1/end", "/api/v1/paddocks/1", "/api/v1/paddock-assignments/end",
            "/api/v1/alerts/1/acknowledge", "/api/v1/settings/thresholds", "/api/v1/simulator/scenarios"])
        {
            Assert.Contains(changes, c => c.Path == expected);
        }

        Assert.True(changes.Count >= 18, $"Only {changes.Count} change operations were found.");
        var before = await EverythingAsync();
        using var host = Public();
        using var client = host.CreateClient();

        foreach (var (method, path) in changes)
        {
            await RefusedAsync(client, method, path);
        }

        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("POST", "/api/v1/unknown")]
    [InlineData("POST", "/")]
    [InlineData("POST", "/health")]
    [InlineData("PUT", "/hubs/monitoring")]
    [InlineData("PATCH", "/hubs/monitoring")]
    [InlineData("DELETE", "/hubs/monitoring/negotiate")]
    [InlineData("POST", "/hubs/monitoring/")]
    [InlineData("POST", "/hubs/monitoring/negotiate/")]
    [InlineData("POST", "/hubs/monitoring/other")]
    [InlineData("POST", "/hubs/monitoring-other")]
    [InlineData("POST", "/Hubs/Monitoring")]
    [InlineData("TRACE", "/api/v1/livestock")]
    [InlineData("PURGE", "/api/v1/livestock")]
    public async Task Unsafe_methods_to_unknown_or_look_alike_paths_are_refused(string method, string path)
    {
        using var host = Public();
        using var client = host.CreateClient();

        await RefusedAsync(client, new HttpMethod(method), path);
    }

    [Fact]
    public async Task A_method_override_header_changes_nothing()
    {
        var before = await EverythingAsync();
        using var host = Public();
        using var client = host.CreateClient();

        using var read = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/v1/paddocks/{1}", UriKind.Relative));
        read.Headers.Add("X-HTTP-Method-Override", "DELETE");
        using var readResponse = await client.SendAsync(read, Token);
        using var write = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/livestock", UriKind.Relative));
        write.Headers.Add("X-HTTP-Method-Override", "GET");
        using var writeResponse = await client.SendAsync(write, Token);

        Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, writeResponse.StatusCode);
        Assert.Equal(before, await EverythingAsync());
    }

    [Fact]
    public async Task Every_read_leaves_the_database_as_it_was()
    {
        await ReportAsync(Outside, battery: 10);
        var reads = Routes().Where(r => r.Method == HttpMethod.Get).ToList();
        Assert.True(reads.Count >= 16, $"Only {reads.Count} reads were found.");
        var before = await EverythingAsync();
        using var host = Public();
        using var client = host.CreateClient();

        foreach (var (_, path) in reads)
        {
            var query = path switch
            {
                "/api/v1/device-assignments" => $"?livestockId={A}",
                _ when path.EndsWith("/movements", StringComparison.Ordinal) =>
                    "?from=2030-03-01T00:00&to=2030-03-02T00:00",
                _ => "",
            };
            using var response = await client.GetAsync(new Uri(path + query, UriKind.Relative), Token);

            Assert.True((int)response.StatusCode < 500 && response.StatusCode != HttpStatusCode.Forbidden,
                $"GET {path}: {response.StatusCode}");
        }

        Assert.Equal(before, await EverythingAsync());
    }

    [Theory]
    [InlineData("Production", null)] // the setting is missing
    [InlineData("Production", "true")]
    [InlineData("Production", "banana")] // unreadable
    [InlineData("Development", "")]
    [InlineData("Development", "0")]
    [InlineData("Development", "true")]
    public async Task AC_DA1_5_anything_but_an_explicit_false_in_Development_is_read_only(
        string environment, string? setting)
    {
        using var host = Host.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            if (setting is not null)
            {
                builder.UseSetting("ReadOnly:Enabled", setting);
            }
        });
        using var client = host.CreateClient();

        await RefusedAsync(client, HttpMethod.Post, "/api/v1/livestock");
        await AssertModeAsync(client, readOnly: true);
    }

    [Fact]
    public async Task The_writable_development_server_says_so_and_accepts_changes()
    {
        await AssertModeAsync(Client, readOnly: false);
        using var response = await Client.PostAsJsonAsync(
            "/api/v1/devices", new { identifier = "COL-NEW" }, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>The configuration the interface reads and every capability agree with each other.</summary>
    private static async Task AssertModeAsync(HttpClient client, bool readOnly)
    {
        var config = await client.GetFromJsonAsync<JsonElement>("/api/v1/config", Token);
        var capabilities = await client.GetFromJsonAsync<JsonElement>("/api/v1/capabilities", Token);

        Assert.Equal(readOnly, config.GetProperty("readOnly").GetBoolean());
        var offered = capabilities.EnumerateObject().ToList();
        Assert.Equal(typeof(CapabilitiesResponse).GetProperties().Length, offered.Count);
        Assert.All(offered, c => Assert.True(c.Value.GetBoolean() == !readOnly, c.Name));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("development-like")]
    public async Task Asking_to_write_outside_Development_stops_the_server_from_starting(string environment)
    {
        using var host = Host.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ReadOnly:Enabled", "false");
        });

        var refused = await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            using var client = host.CreateClient();
            await client.GetAsync(new Uri("/health", UriKind.Relative), Token);
        });
        Assert.Contains("Writing is allowed only in Development", refused.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpTransportType.WebSockets)]
    [InlineData(HttpTransportType.ServerSentEvents)]
    [InlineData(HttpTransportType.LongPolling)]
    public async Task The_hub_connects_announces_and_reconnects_over_each_transport(HttpTransportType transport)
    {
        using var host = Public();
        using var client = host.CreateClient();
        var server = host.Server;
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "hubs/monitoring"), options =>
            {
                options.Transports = transport;
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.WebSocketFactory = async (context, cancellation) =>
                    await server.CreateWebSocketClient().ConnectAsync(context.Uri, cancellation);
            })
            .Build();
        var heard = new SemaphoreSlim(0);
        hub.On<JsonElement>("positionsChanged", _ => heard.Release());
        var simulator = host.Services.GetRequiredService<TelemetrySimulator>();

        // Twice over: connect, hear an internal change, leave; then the same again.
        for (var round = 0; round < 2; round++)
        {
            await hub.StartAsync(Token);
            Clock.Now = Clock.Now.AddMinutes(1);
            await simulator.SetScenarioAsync("COL-A", SimulatorScenario.Normal, Token);

            Assert.True(await heard.WaitAsync(TimeSpan.FromSeconds(10), Token), $"{transport} round {round}");
            await hub.StopAsync(Token);
        }

        Assert.DoesNotContain(Logs.Entries, e => e.Message.StartsWith("Read-only: refused", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_DA1_4_the_simulator_and_alerts_go_on_in_a_read_only_server()
    {
        var before = (await ReadingsAsync()).Count;
        using var host = Public(("Simulator:AutoStart", "true"));
        using var client = host.CreateClient();

        await EventuallyAsync(async () => (await ReadingsAsync()).Count > before);
        Assert.True(host.Services.GetRequiredService<TelemetrySimulator>().State().Running);

        // The same pipeline raises alerts: a collar drained from inside the server.
        Clock.Now = Clock.Now.AddMinutes(1);
        await host.Services.GetRequiredService<TelemetrySimulator>()
            .SetScenarioAsync("COL-A", SimulatorScenario.LowBattery, Token);
        Assert.Contains((AlertType.LowBattery, ColA), await ActiveAsync());
    }

    [Fact]
    public async Task The_simulator_stays_off_unless_configured_to_start()
    {
        using var host = Public();
        using var client = host.CreateClient();

        var state = await client.GetFromJsonAsync<JsonElement>("/api/v1/simulator", Token);

        Assert.False(state.GetProperty("running").GetBoolean());
    }

    [Fact]
    public async Task The_simulator_stops_at_its_limit_of_stored_readings()
    {
        await ReportAsync(Inside);
        var stored = (await ReadingsAsync()).Count;
        using var host = Public(("Simulator:AutoStart", "true"), ("Simulator:MaxStoredReadings", "1"));
        using var client = host.CreateClient();
        var simulator = host.Services.GetRequiredService<TelemetrySimulator>();

        await EventuallyAsync(() => Task.FromResult(!simulator.State().Running));

        Assert.Equal(stored, (await ReadingsAsync()).Count);
        Assert.Contains(Logs.Entries, e => e.Level == LogLevel.Warning
            && e.Message.StartsWith("The simulator stopped", StringComparison.Ordinal));
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        while (!await condition())
        {
            await Task.Delay(20, limit.Token);
        }
    }
}
