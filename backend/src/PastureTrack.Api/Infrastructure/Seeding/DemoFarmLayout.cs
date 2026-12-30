using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Seeding;

/// <summary>
/// Eight adjoining, non-overlapping paddocks near Bendigo, Victoria. The farm is fictional and the
/// boundaries are synthetic: a 4 by 2 grid whose shared corners are nudged so it looks surveyed.
/// </summary>
internal sealed class DemoFarmLayout
{
    public static readonly string[] PaddockNames =
    [
        "North Ridge", "East Meadow", "South Bank", "Willow Flat",
        "Creek Bend", "West Pasture", "Hilltop", "River Field",
    ];

    private const int Columns = 4;
    private const int Rows = 2;
    private const double OriginLatitude = -36.700;
    private const double OriginLongitude = 144.200;
    private const double CellHeight = 0.006;
    private const double CellWidth = 0.008;

    private readonly GeoCoordinate[,] _corners = new GeoCoordinate[Rows + 1, Columns + 1];

    public DemoFarmLayout(Random random)
    {
        for (var row = 0; row <= Rows; row++)
        {
            for (var column = 0; column <= Columns; column++)
            {
                // At most a tenth of a cell, which keeps every paddock convex.
                _corners[row, column] = new GeoCoordinate(
                    OriginLatitude - row * CellHeight + (random.NextDouble() - 0.5) * CellHeight * 0.2,
                    OriginLongitude + column * CellWidth + (random.NextDouble() - 0.5) * CellWidth * 0.2);
            }
        }
    }

    public GeoCoordinate[] Boundary(int paddock)
    {
        var (row, column) = (paddock / Columns, paddock % Columns);
        return [_corners[row, column], _corners[row, column + 1],
            _corners[row + 1, column + 1], _corners[row + 1, column]];
    }

    /// <summary>A point inside the paddock, for u and v between 0 and 1.</summary>
    public GeoCoordinate PointIn(int paddock, double u, double v)
    {
        var corners = Boundary(paddock);
        var top = Between(corners[0], corners[1], u);
        var bottom = Between(corners[3], corners[2], u);
        return Between(top, bottom, v);
    }

    private static GeoCoordinate Between(GeoCoordinate from, GeoCoordinate to, double fraction) => new(
        from.Latitude + (to.Latitude - from.Latitude) * fraction,
        from.Longitude + (to.Longitude - from.Longitude) * fraction);
}
