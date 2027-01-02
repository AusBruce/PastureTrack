using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;

namespace PastureTrack.Domain;

/// <summary>
/// One paddock's boundary, ready to be asked about many positions (BR-009). Build it once and reuse
/// it; it does not follow later changes to the paddock.
/// </summary>
public sealed class PaddockFence
{
    private readonly Polygon _polygon;
    private readonly IPreparedGeometry _prepared;

    public PaddockFence(IReadOnlyList<GeoCoordinate> boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        _polygon = PaddockBoundary.ToPolygon(boundary);
        _prepared = PreparedGeometryFactory.Prepare(_polygon);
    }

    /// <summary>
    /// Inside, on an edge or on a vertex. The tolerance allows for floating-point rounding on sloping
    /// edges only; it is not an allowance for GPS accuracy (open question Q2).
    /// </summary>
    public bool Contains(GeoCoordinate position)
    {
        var point = _polygon.Factory.CreatePoint(new Coordinate(position.Longitude, position.Latitude));
        return _prepared.Covers(point) || _polygon.ExteriorRing.Distance(point) <= PaddockBoundary.Tolerance;
    }
}
