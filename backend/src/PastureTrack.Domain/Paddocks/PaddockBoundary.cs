using System.Globalization;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Valid;

namespace PastureTrack.Domain;

/// <summary>
/// What makes a list of vertices a paddock boundary (AC-008.1, AC-008.2). Nothing is repaired: a shape
/// that is not valid is refused, so that what is stored is what was drawn.
/// </summary>
public static class PaddockBoundary
{
    public const int MaxVertices = 200;

    /// <summary>Degrees, about a tenth of a millimetre: the rounding tolerance of BR-009.</summary>
    public const double Tolerance = 1e-9;

    /// <summary>Square degrees, about a hundredth of a square metre.</summary>
    private const double MinArea = 1e-12;

    private static readonly GeometryFactory Geometry = new();

    /// <summary>
    /// The vertices without a last one that only repeats the first. A boundary is closed by definition,
    /// so that repeat says nothing and the shape is unchanged.
    /// </summary>
    public static IReadOnlyList<GeoCoordinate> Open(IEnumerable<GeoCoordinate> vertices)
    {
        GeoCoordinate[] given = [.. vertices];
        return given.Length > 1 && Same(given[0], given[^1]) ? given[..^1] : given;
    }

    /// <summary>Why an open ring cannot be a boundary, or null if it can.</summary>
    public static string? Problem(IReadOnlyList<GeoCoordinate> vertices)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        if (vertices.Count > MaxVertices)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Use at most {MaxVertices} points.");
        }

        var repeat = FirstRepeat(vertices);
        if (vertices.Count - (repeat is null ? 0 : 1) < 3)
        {
            return "Give at least three different points.";
        }

        if (repeat is var (first, again))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Point {again + 1} repeats point {first + 1}. Give each point once.");
        }

        if (OnOneLine(vertices))
        {
            return "The points lie on one line, so the boundary encloses no area.";
        }

        var polygon = ToPolygon(vertices);
        var check = new IsValidOp(polygon);
        if (!check.IsValid)
        {
            var near = check.ValidationError.Coordinate;
            return string.Create(CultureInfo.InvariantCulture,
                $"The boundary crosses or touches itself near latitude {near.Y:0.000000}, longitude {near.X:0.000000}.");
        }

        return polygon.Area < MinArea ? "The boundary encloses no area." : null;
    }

    /// <summary>A point certainly inside, whatever the shape; the average of the corners need not be.</summary>
    public static GeoCoordinate InteriorPoint(IReadOnlyList<GeoCoordinate> vertices)
    {
        var point = ToPolygon(vertices).InteriorPoint;
        return new GeoCoordinate(point.Y, point.X);
    }

    /// <summary>The one place where named coordinates take the geometry library's order: x is longitude.</summary>
    internal static Polygon ToPolygon(IReadOnlyList<GeoCoordinate> vertices) =>
        Geometry.CreatePolygon(
            [.. vertices.Append(vertices[0]).Select(v => new Coordinate(v.Longitude, v.Latitude))]);

    private static (int First, int Again)? FirstRepeat(IReadOnlyList<GeoCoordinate> vertices)
    {
        for (var again = 1; again < vertices.Count; again++)
        {
            for (var first = 0; first < again; first++)
            {
                if (Same(vertices[first], vertices[again]))
                {
                    return (first, again);
                }
            }
        }

        return null;
    }

    private static bool OnOneLine(IReadOnlyList<GeoCoordinate> vertices)
    {
        var (a, b) = (vertices[0], vertices[1]);
        var (north, east) = (b.Latitude - a.Latitude, b.Longitude - a.Longitude);
        var length = Math.Sqrt((north * north) + (east * east));
        return vertices.All(p =>
            Math.Abs((east * (p.Latitude - a.Latitude)) - (north * (p.Longitude - a.Longitude)))
                <= Tolerance * length);
    }

    private static bool Same(GeoCoordinate a, GeoCoordinate b) =>
        Math.Abs(a.Latitude - b.Latitude) <= Tolerance && Math.Abs(a.Longitude - b.Longitude) <= Tolerance;
}
