namespace PastureTrack.Api.Features.Dashboard;

/// <summary>Headline counts, all taken from one snapshot (FR-001, FR-002).</summary>
/// <param name="TotalLivestock">Animals that are not archived.</param>
/// <param name="ActiveAlerts">Unresolved alerts, acknowledged or not.</param>
/// <param name="UnacknowledgedAlerts">Unresolved alerts that nobody has acknowledged.</param>
/// <param name="AlertsByType">The active alerts, divided by type.</param>
/// <param name="DeviceHealth">The state of the collars now, which alert records need not match.</param>
public sealed record DashboardResponse(
    int TotalLivestock,
    int ActiveAlerts,
    int UnacknowledgedAlerts,
    ActiveAlertsByType AlertsByType,
    DeviceHealth DeviceHealth);

/// <summary>Active alerts of each type. A type with none is zero.</summary>
public sealed record ActiveAlertsByType(int BoundaryBreach, int LowBattery, int Offline);

/// <summary>Collar counts. Online, offline and awaiting first signal add up to the total.</summary>
/// <param name="TotalDevices">All collars, assigned or not.</param>
/// <param name="Online">Heard from within the farm's offline threshold, or exactly at it (BR-007).</param>
/// <param name="Offline">Silent for longer than the threshold, or assigned that long without a report.</param>
/// <param name="LowBattery">Last known battery below the farm's threshold (BR-006). Overlaps the others.</param>
/// <param name="AwaitingFirstSignal">Never reported, and not yet counted as offline.</param>
public sealed record DeviceHealth(int TotalDevices, int Online, int Offline, int LowBattery, int AwaitingFirstSignal);
