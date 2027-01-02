using Microsoft.AspNetCore.SignalR;

namespace PastureTrack.Api.Infrastructure.Live;

/// <summary>Told after a commit. An implementation must not hold up or fail the caller.</summary>
public interface ILiveNotifier
{
    void Publish(LiveChanges changes);
}

/// <summary>A notice that something changed, to be read again over REST.</summary>
/// <param name="Version">Version of this message's shape.</param>
/// <param name="DataSetId">Which data this is about, or null if the change did not read the farm.</param>
/// <param name="Revision">The farm's live revision after the change, or null likewise.</param>
public sealed record LiveNotice(int Version, string? DataSetId, long? Revision);

/// <summary>New positions from one telemetry batch.</summary>
public sealed record PositionsChanged(
    int Version, string? DataSetId, long? Revision, IReadOnlyCollection<LivePosition> Positions);

/// <summary>
/// Sends what changed to every connected client. Nothing is stored or resent: REST is the truth, and
/// a client that misses a message finds out when it next reads (ADR 0005).
/// </summary>
public sealed partial class SignalRLiveNotifier(
    IHubContext<MonitoringHub> hub, ILogger<SignalRLiveNotifier> logger) : ILiveNotifier
{
    public const string PositionsChangedMethod = "positionsChanged";
    public const string DevicesChangedMethod = "devicesChanged";
    public const string AlertsChangedMethod = "alertsChanged";

    private const int PayloadVersion = 1;

    public void Publish(LiveChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var notice = new LiveNotice(PayloadVersion, changes.DataSetId, changes.Revision);
        if (changes.Positions.Count > 0)
        {
            _ = SendAsync(PositionsChangedMethod, new PositionsChanged(
                PayloadVersion, changes.DataSetId, changes.Revision, [.. changes.Positions]));
        }

        if (changes.Records)
        {
            _ = SendAsync(DevicesChangedMethod, notice);
        }

        if (changes.Alerts)
        {
            _ = SendAsync(AlertsChangedMethod, notice);
        }
    }

    // Not awaited by the caller, and given no request's token: the change is committed already.
    private async Task SendAsync(string method, object payload)
    {
        try
        {
            await hub.Clients.All.SendAsync(method, payload);
        }
#pragma warning disable CA1031 // Any failure here is only a missed hint.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            PublishFailed(method, exception);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Publishing {Method} failed. Clients catch up when they next read.")]
    private partial void PublishFailed(string method, Exception exception);
}
