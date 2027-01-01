namespace PastureTrack.Api.Features.Livestock;

/// <summary>One animal with what is current about it. A missing relationship or value is null.</summary>
/// <param name="Id">Key of the animal.</param>
/// <param name="Identifier">The farm's identifier.</param>
/// <param name="Name">Null when the animal has none.</param>
/// <param name="Type">Cattle or Sheep.</param>
/// <param name="ArchivedAt">When the animal left the herd, or null while it is in it.</param>
/// <param name="Version">Sent back with an update, so that a stale one is refused.</param>
/// <param name="TimeZone">The farm's IANA timezone, for showing the times (BR-012).</param>
/// <param name="Paddock">The current paddock, or null.</param>
/// <param name="Collar">The collar worn now, or null.</param>
/// <param name="LastLocation">The animal's own latest reading, or null when it has none.</param>
/// <param name="ActiveAlerts">Unresolved alerts about the animal itself, newest first.</param>
public sealed record LivestockDetailResponse(
    long Id,
    string Identifier,
    string? Name,
    string Type,
    DateTime? ArchivedAt,
    int Version,
    string TimeZone,
    LivestockPaddock? Paddock,
    LivestockCollar? Collar,
    LivestockLocation? LastLocation,
    IReadOnlyList<LivestockAlert> ActiveAlerts);

public sealed record LivestockPaddock(long Id, string Name, long AssignmentId);

/// <param name="Id">Key of the collar.</param>
/// <param name="Identifier">The collar's identifier.</param>
/// <param name="Status">Online, Offline or AwaitingFirstSignal (BR-007, A7).</param>
/// <param name="BatteryPercent">Last known level, or null when none has been reported. Zero is a reading.</param>
/// <param name="LastReceivedAt">When the server last heard from the collar, or null.</param>
/// <param name="Label">The farm's own description of the collar, or null.</param>
/// <param name="AssignmentId">Sent back to end or replace this assignment and no later one.</param>
public sealed record LivestockCollar(
    long Id,
    string Identifier,
    CollarStatus Status,
    double? BatteryPercent,
    DateTime? LastReceivedAt,
    long AssignmentId,
    string? Label);

/// <param name="Latitude">WGS 84.</param>
/// <param name="Longitude">WGS 84.</param>
/// <param name="RecordedAt">When the collar recorded the position.</param>
/// <param name="IsStale">The position must not be taken as current (BR-013).</param>
public sealed record LivestockLocation(double Latitude, double Longitude, DateTime RecordedAt, bool IsStale);

/// <param name="Id">Key of the alert.</param>
/// <param name="Type">BoundaryBreach, LowBattery or Offline.</param>
/// <param name="RaisedAt">When the episode began.</param>
/// <param name="AcknowledgedAt">Null until someone has seen it; acknowledged alerts stay active (BR-014).</param>
public sealed record LivestockAlert(long Id, string Type, DateTime RaisedAt, DateTime? AcknowledgedAt);
