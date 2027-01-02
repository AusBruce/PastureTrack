using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Simulation;

/// <summary>
/// Plausible movement for simulated animals, on coordinates in degrees. This is not geofencing: it
/// raises nothing and judges nothing, it only decides where a pretend collar goes next.
/// </summary>
internal static class Movement
{
    private const double MinStep = 0.00004; // about 4 m
    private const double MaxStep = 0.00014; // about 15 m
    private const double HomeStep = 0.0006; // about 60 m, for walking back into a paddock
    private const double BreachMargin = 0.0005; // about 55 m outside

    /// <summary>Whether a point is inside the polygon, by ray casting.</summary>
    public static bool Contains(IReadOnlyList<GeoCoordinate> polygon, GeoCoordinate point)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var (a, b) = (polygon[i], polygon[j]);
            if ((a.Latitude > point.Latitude) != (b.Latitude > point.Latitude)
                && point.Longitude < ((b.Longitude - a.Longitude) * (point.Latitude - a.Latitude)
                    / (b.Latitude - a.Latitude)) + a.Longitude)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>
    /// The average of the corners, or for a shape that does not hold it, such as an L, another point
    /// inside.
    /// </summary>
    public static GeoCoordinate Centre(IReadOnlyList<GeoCoordinate> polygon)
    {
        var average = new GeoCoordinate(polygon.Average(p => p.Latitude), polygon.Average(p => p.Longitude));
        return Contains(polygon, average) ? average : PaddockBoundary.InteriorPoint(polygon);
    }

    /// <summary>A point near the centre, spread over the middle of the polygon.</summary>
    public static GeoCoordinate SomewhereIn(IReadOnlyList<GeoCoordinate> polygon, Random random)
    {
        var centre = Centre(polygon);
        var corner = polygon[random.Next(polygon.Count)];
        var towards = random.NextDouble() * 0.7;
        var somewhere = new GeoCoordinate(
            centre.Latitude + ((corner.Latitude - centre.Latitude) * towards),
            centre.Longitude + ((corner.Longitude - centre.Longitude) * towards));
        // The way to a corner can leave a concave shape.
        return Contains(polygon, somewhere) ? somewhere : centre;
    }

    /// <summary>A point certainly outside: just north of the polygon's northernmost vertex.</summary>
    public static GeoCoordinate Outside(IReadOnlyList<GeoCoordinate> polygon, Random random)
    {
        var centre = Centre(polygon);
        return Clamp(
            polygon.Max(p => p.Latitude) + BreachMargin + (random.NextDouble() * MaxStep),
            centre.Longitude + ((random.NextDouble() - 0.5) * BreachMargin));
    }

    /// <summary>
    /// One short step on a wandering heading, turning back rather than leaving the allowed area. The
    /// animal stays put if no direction tried is allowed.
    /// </summary>
    public static (GeoCoordinate Position, double Heading) Wander(
        GeoCoordinate from, double heading, Func<GeoCoordinate, bool> allowed, Random random)
    {
        var turn = (random.NextDouble() - 0.5) * 1.2;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var direction = heading + turn + (attempt * Math.PI / 2);
            var step = MinStep + (random.NextDouble() * (MaxStep - MinStep));
            var next = Clamp(
                from.Latitude + (Math.Cos(direction) * step), from.Longitude + (Math.Sin(direction) * step));
            if (allowed(next))
            {
                return (next, direction);
            }
        }

        return (from, heading + Math.PI);
    }

    /// <summary>One longer step straight towards a point, without passing it.</summary>
    public static GeoCoordinate Towards(GeoCoordinate from, GeoCoordinate to)
    {
        var (north, east) = (to.Latitude - from.Latitude, to.Longitude - from.Longitude);
        var distance = Math.Sqrt((north * north) + (east * east));
        return distance <= HomeStep
            ? to
            : Clamp(from.Latitude + (north / distance * HomeStep), from.Longitude + (east / distance * HomeStep));
    }

    // To the precision a reading is sent with, so that what is tested against a fence is what is judged.
    private static GeoCoordinate Clamp(double latitude, double longitude) =>
        new(
            Math.Round(Math.Clamp(latitude, -90, 90), 6),
            Math.Round(Math.Clamp(longitude, -180, 180), 6));
}
