using Microsoft.AspNetCore.SignalR;

namespace PastureTrack.Api.Infrastructure.Live;

/// <summary>
/// Broadcasts only. It declares no method a client could call, and connecting or leaving changes
/// nothing, which is what lets a read-only server expose it (DA-001, ADR 0008).
/// </summary>
public sealed class MonitoringHub : Hub
{
    public const string Path = "/hubs/monitoring";
}
