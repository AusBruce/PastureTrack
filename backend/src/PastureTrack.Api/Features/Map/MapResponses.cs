using PastureTrack.Api.Features.Livestock;

namespace PastureTrack.Api.Features.Map;

/// <summary>Where the animals in the herd are, read at one instant.</summary>
/// <param name="DataSetId">Changes when the data is replaced, so that a client discards what it holds.</param>
/// <param name="AsOfRevision">The live revision these positions were read at.</param>
/// <param name="TimeZone">The farm's IANA timezone, for showing the times (BR-012).</param>
/// <param name="GeneratedAt">The instant staleness and connectivity were judged at.</param>
/// <param name="FreshnessMinutes">How old a current position may be (proposed, Q3).</param>
/// <param name="ActiveAnimals">Animals in the herd, plotted or not.</param>
/// <param name="WithoutLocation">Animals with no position, which are not plotted (AC-003.4).</param>
/// <param name="Items">One per animal with a position, by identifier. Archived animals are left out.</param>
public sealed record MapPositionsResponse(
    string DataSetId,
    long AsOfRevision,
    string TimeZone,
    DateTime GeneratedAt,
    int FreshnessMinutes,
    int ActiveAnimals,
    int WithoutLocation,
    IReadOnlyList<MapPosition> Items);

/// <param name="Id">Key of the animal.</param>
/// <param name="Identifier">The farm's identifier.</param>
/// <param name="Name">Null when the animal has none.</param>
/// <param name="Type">Cattle or Sheep.</param>
/// <param name="Latitude">WGS 84.</param>
/// <param name="Longitude">WGS 84.</param>
/// <param name="RecordedAt">When the collar recorded the position.</param>
/// <param name="IsStale">The position must not be taken as current (BR-013).</param>
/// <param name="CollarStatus">The collar worn now, or Unassigned.</param>
/// <param name="CollarIdentifier">Null when the animal wears none.</param>
/// <param name="Revision">The live revision of the animal's last change.</param>
public sealed record MapPosition(
    long Id,
    string Identifier,
    string? Name,
    string Type,
    double Latitude,
    double Longitude,
    DateTime RecordedAt,
    bool IsStale,
    CollarStatus CollarStatus,
    string? CollarIdentifier,
    long Revision);

/// <summary>The paddocks as the map draws them.</summary>
/// <param name="Id">Key of the paddock.</param>
/// <param name="Name">Its name.</param>
/// <param name="Boundary">The stored vertices in order, or null when they cannot be drawn.</param>
/// <param name="AssignedAnimals">
/// Animals in the herd assigned to it. An assignment says where an animal is expected to be, not where
/// its collar last placed it.
/// </param>
public sealed record MapPaddock(long Id, string Name, IReadOnlyList<MapVertex>? Boundary, int AssignedAnimals);

public sealed record MapVertex(double Latitude, double Longitude);

/// <summary>What the application needs before it can draw a map.</summary>
/// <param name="Tiles">The background map, or null when none is configured.</param>
/// <param name="RefreshSeconds">How often an open map asks for positions again (proposed, Q9).</param>
/// <param name="ReconcileSeconds">How often other open views read again, in case a notice was missed.</param>
/// <param name="ReadOnly">Nothing can be changed here; the interface says so (DA-001).</param>
public sealed record ConfigResponse(MapTiles? Tiles, int RefreshSeconds, int ReconcileSeconds, bool ReadOnly);

public sealed record MapTiles(string Url, string Attribution, string AttributionUrl, int MaxZoom);
