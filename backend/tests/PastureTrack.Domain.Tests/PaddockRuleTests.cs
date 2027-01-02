namespace PastureTrack.Domain.Tests;

public sealed class PaddockRuleTests
{
    private static readonly DateTime Now = new(2027, 1, 15, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>Named latitude then longitude, as everywhere outside the geometry library.</summary>
    private static GeoCoordinate[] Ring(params (double Latitude, double Longitude)[] points) =>
        [.. points.Select(p => new GeoCoordinate(p.Latitude, p.Longitude))];

    private static readonly GeoCoordinate[] Square =
        Ring((-36.70, 144.20), (-36.70, 144.21), (-36.71, 144.21), (-36.71, 144.20));

    [Fact]
    public void A_triangle_a_square_and_a_concave_shape_are_boundaries()
    {
        var shape = Ring((0, 0), (0, 3), (1, 3), (1, 1), (3, 1), (3, 0));

        Assert.Null(PaddockBoundary.Problem(Ring((0, 0), (0, 1), (1, 0))));
        Assert.Null(PaddockBoundary.Problem(Square));
        Assert.Null(PaddockBoundary.Problem(shape));
        // Either way round.
        Assert.Null(PaddockBoundary.Problem([.. Square.Reverse()]));
    }

    [Fact]
    public void Fewer_than_three_different_points_are_refused()
    {
        Assert.Equal("Give at least three different points.", PaddockBoundary.Problem([]));
        Assert.Equal("Give at least three different points.", PaddockBoundary.Problem(Ring((0, 0), (0, 1))));
        Assert.Equal("Give at least three different points.",
            PaddockBoundary.Problem(Ring((0, 0), (0, 1), (0, 0))));
        Assert.Equal("Give at least three different points.",
            PaddockBoundary.Problem(Ring((0, 0), (0, 1), (0, 1 + 1e-10))));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_repeated_point_is_named(int copied)
    {
        var ring = Square.ToList();
        ring.Insert(3, ring[copied]);

        Assert.Equal($"Point 4 repeats point {copied + 1}. Give each point once.", PaddockBoundary.Problem(ring));
    }

    [Fact]
    public void A_last_point_that_repeats_the_first_closes_the_ring_and_changes_nothing()
    {
        var closed = Square.Append(Square[0]).ToArray();

        Assert.Equal(Square, PaddockBoundary.Open(closed));
        Assert.Equal(Square, new Paddock(1, "North", closed).Boundary());
        // Open already, it is left alone.
        Assert.Equal(Square, PaddockBoundary.Open(Square));
    }

    [Fact]
    public void Points_on_one_line_enclose_nothing()
    {
        const string expected = "The points lie on one line, so the boundary encloses no area.";

        Assert.Equal(expected, PaddockBoundary.Problem(Ring((0, 0), (0, 1), (0, 2))));
        Assert.Equal(expected, PaddockBoundary.Problem(Ring((0, 0), (1, 1), (2, 2), (3, 3))));
    }

    [Fact]
    public void A_boundary_with_next_to_no_area_is_refused() =>
        Assert.Equal("The boundary encloses no area.",
            PaddockBoundary.Problem(Ring((0, 0), (0, 0.0000001), (0.000000005, 0.00000005))));

    [Fact]
    public void A_boundary_that_crosses_itself_is_refused_and_says_where()
    {
        var bowTie = Ring((0, 0), (1, 1), (1, 0), (0, 1));

        Assert.Equal("The boundary crosses or touches itself near latitude 0.500000, longitude 0.500000.",
            PaddockBoundary.Problem(bowTie));
    }

    [Fact]
    public void A_boundary_that_touches_itself_is_refused()
    {
        // A corner resting on another side, and a spike that doubles back.
        var touching = Ring((0, 0), (0, 4), (4, 4), (0, 2), (4, 0));
        var spike = Ring((0, 0), (0, 4), (0, 2), (4, 2));

        Assert.StartsWith("The boundary crosses or touches itself", PaddockBoundary.Problem(touching));
        Assert.StartsWith("The boundary crosses or touches itself", PaddockBoundary.Problem(spike));
    }

    [Fact]
    public void A_boundary_has_a_greatest_number_of_points()
    {
        GeoCoordinate[] Circle(int points) => [.. Enumerable.Range(0, points).Select(i =>
            new GeoCoordinate(Math.Sin(2 * Math.PI * i / points), Math.Cos(2 * Math.PI * i / points)))];

        Assert.Null(PaddockBoundary.Problem(Circle(PaddockBoundary.MaxVertices)));
        Assert.Equal("Use at most 200 points.", PaddockBoundary.Problem(Circle(201)));
    }

    [Theory]
    [InlineData(90.000001, 0)]
    [InlineData(-90.000001, 0)]
    [InlineData(0, 180.000001)]
    [InlineData(0, -180.000001)]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public void A_coordinate_off_the_earth_is_refused(double latitude, double longitude) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeoCoordinate(latitude, longitude));

    [Fact]
    public void The_interior_point_of_a_concave_shape_is_inside_it()
    {
        // The average of the corners of this L lies outside it.
        var shape = Ring((0, 0), (0, 10), (1, 10), (1, 1), (10, 1), (10, 0));

        var point = PaddockBoundary.InteriorPoint(shape);

        Assert.True(point.Latitude is > 0 and < 10 && point.Longitude is > 0 and < 10);
        Assert.True(point.Latitude < 1 || point.Longitude < 1);
    }

    [Fact]
    public void A_paddock_is_not_made_from_an_invalid_boundary()
    {
        var bowTie = Ring((0, 0), (1, 1), (1, 0), (0, 1));

        Assert.Throws<ArgumentException>(() => new Paddock(1, "North", bowTie));
        Assert.Throws<ArgumentException>(() => new Paddock(1, "  ", Square));
        Assert.Throws<ArgumentException>(() => new Paddock(1, new string('a', Paddock.NameMaxLength + 1), Square));
    }

    [Fact]
    public void A_revision_counts_only_when_something_differs()
    {
        var paddock = new Paddock(1, " North ", Square);
        Assert.Equal("North", paddock.Name);

        Assert.False(paddock.Revise("North", Square.Append(Square[0]).ToArray()));
        Assert.Equal(0, paddock.Version);
        Assert.True(paddock.Revise("South", Square));
        Assert.True(paddock.Revise("South", Ring((0, 0), (0, 1), (1, 0))));
        Assert.Equal(2, paddock.Version);
        Assert.Throws<ArgumentException>(() => paddock.Revise("South", Ring((0, 0), (0, 1))));
        Assert.Equal(3, paddock.Boundary().Count);
    }

    [Fact]
    public void A_retired_paddock_keeps_its_first_retirement_and_cannot_be_edited()
    {
        var paddock = new Paddock(1, "North", Square);

        paddock.Retire(Now);
        paddock.Retire(Now.AddDays(1));

        Assert.Equal(Now, paddock.RetiredAt);
        Assert.Equal(1, paddock.Version);
        Assert.Throws<InvalidOperationException>(() => paddock.Revise("South", Square));
    }

    [Fact]
    [Trait("Rule", "BR-012")]
    public void A_paddock_is_retired_at_a_UTC_time() =>
        Assert.Throws<ArgumentException>(() => new Paddock(1, "North", Square).Retire(DateTime.Now));
}
