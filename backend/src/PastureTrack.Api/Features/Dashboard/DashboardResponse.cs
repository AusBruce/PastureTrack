namespace PastureTrack.Api.Features.Dashboard;

/// <summary>Headline counts, all taken from one snapshot (FR-001).</summary>
/// <param name="TotalLivestock">Animals that are not archived.</param>
/// <param name="ActiveAlerts">Unresolved alerts, acknowledged or not.</param>
/// <param name="UnacknowledgedAlerts">Unresolved alerts that nobody has acknowledged.</param>
/// <param name="AlertsByType">The active alerts, divided by type.</param>
public sealed record DashboardResponse(
    int TotalLivestock, int ActiveAlerts, int UnacknowledgedAlerts, ActiveAlertsByType AlertsByType);

/// <summary>Active alerts of each type. A type with none is zero.</summary>
public sealed record ActiveAlertsByType(int BoundaryBreach, int LowBattery, int Offline);
