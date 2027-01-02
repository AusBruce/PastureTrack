using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PastureTrack.Api.Features.Telemetry;
using PastureTrack.Api.Infrastructure.Live;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>FR-014 on the server: a real SignalR client against the real hub.</summary>
public sealed class LiveUpdateTests : AlertFixture
{
    private static HubConnection Connection(TestServer server) => new HubConnectionBuilder()
        .WithUrl(new Uri(server.BaseAddress, "hubs/monitoring"), options =>
        {
            options.HttpMessageHandlerFactory = _ => server.CreateHandler();
            options.Transports = HttpTransportType.LongPolling;
        })
        .Build();

    private async Task<(HubConnection Hub, Channel<(string Method, JsonElement Payload)> Messages)> ListenAsync()
    {
        var hub = Connection(Host.Server);
        var messages = Channel.CreateUnbounded<(string, JsonElement)>();
        foreach (var method in (string[])["positionsChanged", "devicesChanged", "alertsChanged"])
        {
            hub.On<JsonElement>(method, payload => messages.Writer.TryWrite((method, payload.Clone())));
        }

        await hub.StartAsync(Token);
        return (hub, messages);
    }

    private static async Task<Dictionary<string, JsonElement>> NextAsync(
        Channel<(string Method, JsonElement Payload)> messages, int count)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        var received = new Dictionary<string, JsonElement>();
        while (received.Count < count)
        {
            var (method, payload) = await messages.Reader.ReadAsync(limit.Token);
            received.Add(method, payload);
        }

        return received;
    }

    [Fact]
    public async Task AC014_1_a_committed_batch_is_announced_once_with_positions_and_revision()
    {
        var (hub, messages) = await ListenAsync();
        await using var _ = hub;
        Clock.Now = Start.AddMinutes(1);

        await IngestAsync(
            Reading("COL-A", Clock.Now, Outside, battery: 5), Reading("COL-C", Clock.Now, Inside));

        var received = await NextAsync(messages, 3);
        var positions = received["positionsChanged"];
        Assert.Equal(1, positions.GetProperty("version").GetInt32());
        Assert.Equal(await RevisionAsync(), positions.GetProperty("revision").GetInt64());
        Assert.False(string.IsNullOrEmpty(positions.GetProperty("dataSetId").GetString()));
        Assert.Equal([A, B], positions.GetProperty("positions").EnumerateArray()
            .Select(p => p.GetProperty("id").GetInt64()).Order());
        var first = positions.GetProperty("positions").EnumerateArray().Single(p => p.GetProperty("id").GetInt64() == A);
        Assert.Equal((Outside, false, await RevisionAsync()), (first.GetProperty("latitude").GetDouble(),
            first.GetProperty("isStale").GetBoolean(), first.GetProperty("revision").GetInt64()));
        Assert.Equal(await RevisionAsync(), received["alertsChanged"].GetProperty("revision").GetInt64());
    }

    [Fact]
    public async Task Commands_announce_what_they_changed_and_nothing_when_they_change_nothing()
    {
        await ReportAsync(Outside);
        await Monitor.CheckAsync(Token); // the collar never heard from is recorded as offline now, not below
        var (hub, messages) = await ListenAsync();
        await using var _ = hub;
        var id = (await AlertsAsync(AlertType.BoundaryBreach))[0].Id;

        await AcknowledgeAsync(id);
        Assert.Equal(["alertsChanged"], (await NextAsync(messages, 1)).Keys);

        await AcknowledgeAsync(id); // nothing new
        await SaveThresholdsAsync(20, 15, 0); // nothing new
        await SaveThresholdsAsync(0, 15, 0); // refused
        await SaveThresholdsAsync(25, 15, 0);
        Assert.Equal(["devicesChanged"], (await NextAsync(messages, 1)).Keys);

        await RedrawAsync(south: -37.03, north: -37);
        Assert.Equal(["alertsChanged", "devicesChanged"], (await NextAsync(messages, 2)).Keys.Order());
        Assert.False(messages.Reader.TryRead(out var _));
    }

    [Fact]
    public async Task Nothing_is_announced_for_a_transaction_that_rolls_back()
    {
        var (hub, messages) = await ListenAsync();
        await using var _ = hub;
        await SqlAsync("""
            CREATE TRIGGER no_alerts BEFORE INSERT ON Alerts
            BEGIN SELECT RAISE(ABORT, 'no alerts'); END
            """);
        Clock.Now = Start.AddMinutes(1);
        await Assert.ThrowsAnyAsync<Exception>(() => IngestAsync(Reading("COL-A", Clock.Now, Outside)));
        await SqlAsync("DROP TRIGGER no_alerts");

        // The next message to arrive is the next commit's.
        await IngestAsync(Reading("COL-A", Clock.Now.AddSeconds(1), Inside));

        var received = await NextAsync(messages, 2);
        Assert.Equal(["devicesChanged", "positionsChanged"], received.Keys.Order());
        Assert.Equal(Inside,
            received["positionsChanged"].GetProperty("positions")[0].GetProperty("latitude").GetDouble());
    }

    [Fact]
    public async Task A_notifier_that_fails_costs_the_caller_nothing_and_the_write_stands()
    {
        var notifier = new FailingNotifier();
        using var host = Host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILiveNotifier>(notifier)));
        Clock.Now = Start.AddMinutes(1);

        var result = await host.Services.GetRequiredService<TelemetryIngestion>()
            .IngestAsync([Reading("COL-A", Clock.Now, Outside)], Token);

        Assert.Equal((1, 1), (result.Accepted, notifier.Calls)); // and it was not run again
        Assert.Single(await ReadingsAsync());
        Assert.Single(await AlertsAsync());
    }

    [Fact]
    public async Task A_message_that_cannot_be_sent_is_logged_and_the_write_stands()
    {
        using var host = Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<HubLifetimeManager<MonitoringHub>, UnreachableClients>()));
        Clock.Now = Start.AddMinutes(1);

        await host.Services.GetRequiredService<TelemetryIngestion>()
            .IngestAsync([Reading("COL-A", Clock.Now, Outside)], Token);

        Assert.Single(await ReadingsAsync());
        var warnings = Logs.Entries
            .Where(entry => entry.Level == LogLevel.Warning && entry.Message.StartsWith("Publishing ", StringComparison.Ordinal))
            .Select(entry => entry.Message.Split(' ')[1])
            .Order();
        Assert.Equal(["alertsChanged", "devicesChanged", "positionsChanged"], warnings);
    }

    private sealed class UnreachableClients(ILogger<DefaultHubLifetimeManager<MonitoringHub>> logger)
        : DefaultHubLifetimeManager<MonitoringHub>(logger)
    {
        public override Task SendAllAsync(
            string methodName, object?[] args, CancellationToken cancellationToken = default) =>
            Task.FromException(new IOException("The network is down."));
    }

    [Theory]
    [InlineData("AcknowledgeAlert")]
    [InlineData("SendAsync")]
    [InlineData("positionsChanged")]
    public async Task The_hub_accepts_no_calls(string method)
    {
        var (hub, _) = await ListenAsync();
        await using var __ = hub;

        await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(method, 1L, Token));
        Assert.Empty(typeof(MonitoringHub).GetMethods(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.DeclaredOnly));
    }

    [Theory]
    [InlineData("Development", "true")]
    [InlineData("Production", "true")] // the usual deployed setting
    public async Task A_read_only_server_connects_clients_and_refuses_alert_and_settings_writes(
        string environment, string readOnly)
    {
        await ReportAsync(Outside);
        var id = (await AlertsAsync())[0].Id;
        using var host = Host.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ReadOnly:Enabled", readOnly);
        });
        using var client = host.CreateClient();
        await using var hub = Connection(host.Server);

        await hub.StartAsync(Token);
        Assert.Equal(HubConnectionState.Connected, hub.State);

        var capabilities = await client.GetFromJsonAsync<JsonElement>("/api/v1/capabilities", Token);
        Assert.False(capabilities.GetProperty("alertWrites").GetBoolean());
        Assert.False(capabilities.GetProperty("settingsWrites").GetBoolean());
        using var acknowledged = await client.PostAsJsonAsync($"/api/v1/alerts/{id}/acknowledge", new { }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, acknowledged.StatusCode);
        using var saved = await client.PutAsJsonAsync("/api/v1/settings/thresholds",
            new { lowBatteryPercent = 50, offlineMinutes = 15, version = 0 }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, saved.StatusCode);
        Assert.Null((await AlertsAsync())[0].AcknowledgedAt);
        using var read = await client.GetAsync(new Uri("/api/v1/alerts", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    private sealed class FailingNotifier : ILiveNotifier
    {
        public int Calls { get; private set; }

        public void Publish(LiveChanges changes)
        {
            Calls++;
            throw new InvalidOperationException("The hub is away.");
        }
    }
}
