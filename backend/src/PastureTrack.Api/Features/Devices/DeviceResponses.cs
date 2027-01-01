namespace PastureTrack.Api.Features.Devices;

/// <summary>One page of the collars, and how many there are in all.</summary>
/// <param name="Items">The collars on this page, by identifier.</param>
/// <param name="Page">The page number, from 1.</param>
/// <param name="PageSize">How many a page holds.</param>
/// <param name="TotalCount">All collars.</param>
/// <param name="TimeZone">The farm's IANA timezone, for showing the times (BR-012).</param>
public sealed record DeviceListResponse(
    IReadOnlyList<DeviceListItem> Items, int Page, int PageSize, int TotalCount, string TimeZone);

/// <param name="Id">Key of the collar.</param>
/// <param name="Identifier">The collar's identifier.</param>
/// <param name="Label">The farm's own description, or null.</param>
/// <param name="Livestock">The animal wearing it now, or null when unassigned.</param>
/// <param name="BatteryPercent">Last known level, or null when none has been reported. Zero is a reading.</param>
/// <param name="IsLowBattery">Below the farm's threshold (BR-006). False when the level is unknown.</param>
/// <param name="Connectivity">Online, Offline or AwaitingFirstSignal (BR-007, A7).</param>
/// <param name="LastReceivedAt">When the server last heard from the collar, or null if never.</param>
public sealed record DeviceListItem(
    long Id,
    string Identifier,
    string? Label,
    DeviceWearer? Livestock,
    double? BatteryPercent,
    bool IsLowBattery,
    string Connectivity,
    DateTime? LastReceivedAt);

/// <summary>The animal wearing a collar now.</summary>
public sealed record DeviceWearer(long Id, string Identifier, string? Name);

/// <summary>One collar.</summary>
/// <param name="Id">Key of the collar.</param>
/// <param name="Identifier">The collar's identifier.</param>
/// <param name="Label">As in the list.</param>
/// <param name="Version">Sent back with an update, so that a stale one is refused.</param>
/// <param name="Livestock">The animal wearing it now, or null when unassigned.</param>
/// <param name="BatteryPercent">As in the list.</param>
/// <param name="IsLowBattery">As in the list.</param>
/// <param name="Connectivity">As in the list.</param>
/// <param name="LastReceivedAt">As in the list.</param>
/// <param name="LastLocation">Where the collar last reported from, whoever wore it, or null.</param>
/// <param name="TimeZone">The farm's IANA timezone (BR-012).</param>
/// <param name="AssignmentId">The current assignment, or null when unassigned. Sent back to end it.</param>
public sealed record DeviceDetailResponse(
    long Id,
    string Identifier,
    string? Label,
    int Version,
    DeviceWearer? Livestock,
    double? BatteryPercent,
    bool IsLowBattery,
    string Connectivity,
    DateTime? LastReceivedAt,
    DeviceLocation? LastLocation,
    string TimeZone,
    long? AssignmentId);

/// <param name="Latitude">WGS 84.</param>
/// <param name="Longitude">WGS 84.</param>
/// <param name="RecordedAt">When the collar recorded the position.</param>
/// <param name="Freshness">Stale, or Unknown. No position is reported as current while Q3 is open.</param>
public sealed record DeviceLocation(double Latitude, double Longitude, DateTime RecordedAt, string Freshness);
