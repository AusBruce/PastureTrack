namespace PastureTrack.Domain.Tests;

public class GeofenceTests
{
    // Latitude, longitude. A square, and an L with its bite out of the north-east.
    private static readonly PaddockFence Square = Fence((-36.70, 144.20), (-36.70, 144.21), (-36.71, 144.21), (-36.71, 144.20));

    private static readonly PaddockFence Bent = Fence(
        (-36.70, 144.20), (-36.70, 144.21), (-36.71, 144.21), (-36.71, 144.22), (-36.72, 144.22), (-36.72, 144.20));

    private static PaddockFence Fence(params (double Latitude, double Longitude)[] corners) =>
        new([.. corners.Select(c => new GeoCoordinate(c.Latitude, c.Longitude))]);

    [Theory]
    [InlineData(-36.705, 144.205, true)] // inside
    [InlineData(-36.70, 144.205, true)] // on the north edge (BR-009)
    [InlineData(-36.705, 144.21, true)] // on the east edge
    [InlineData(-36.70, 144.20, true)] // on a corner
    [InlineData(-36.71, 144.21, true)] // on another
    [InlineData(-36.699999, 144.205, false)] // about 11 cm north
    [InlineData(-36.705, 144.210001, false)] // about 9 cm east
    [InlineData(-36.72, 144.205, false)]
    public void BR009_a_point_on_the_boundary_is_inside(double latitude, double longitude, bool inside) =>
        Assert.Equal(inside, Square.Contains(new GeoCoordinate(latitude, longitude)));

    [Theory]
    [InlineData(-36.715, 144.215, true)] // in the foot of the L
    [InlineData(-36.705, 144.205, true)] // in its upright
    [InlineData(-36.705, 144.215, false)] // in the bite, which a bounding box would include
    [InlineData(-36.71, 144.215, true)] // on the inner edge
    public void BR008_a_concave_paddock_is_judged_by_its_shape(double latitude, double longitude, bool inside) =>
        Assert.Equal(inside, Bent.Contains(new GeoCoordinate(latitude, longitude)));

    [Fact]
    public void BR009_the_tolerance_covers_rounding_on_a_sloping_edge_and_no_more()
    {
        var triangle = Fence((0, 0), (1, 3), (0, 3));
        var onTheSlope = new GeoCoordinate(1.0 / 3, 1); // not exactly representable
        var beyondIt = new GeoCoordinate((1.0 / 3) + 1e-7, 1);

        Assert.True(triangle.Contains(onTheSlope));
        Assert.False(triangle.Contains(beyondIt));
    }

    [Fact]
    public void BR008_there_is_no_evidence_without_a_current_position_or_a_readable_boundary()
    {
        GeoCoordinate outside = new(-36.72, 144.205), inside = new(-36.705, 144.205);

        Assert.True(AlertRules.Breaching(assigned: true, Square, outside));
        Assert.False(AlertRules.Breaching(assigned: true, Square, inside));
        Assert.Null(AlertRules.Breaching(assigned: true, Square, current: null));
        Assert.Null(AlertRules.Breaching(assigned: true, fence: null, outside));
    }

    [Fact]
    public void AC011_6_an_animal_with_no_paddock_is_not_breaching_wherever_it_is()
    {
        Assert.False(AlertRules.Breaching(assigned: false, fence: null, new GeoCoordinate(0, 0)));
        Assert.False(AlertRules.Breaching(assigned: false, fence: null, current: null));
    }
}

public class AlertEpisodeTests
{
    private static readonly DateTime Noon = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(true, false, AlertChange.Raise)]
    [InlineData(true, true, AlertChange.None)] // BR-010: it goes on
    [InlineData(false, true, AlertChange.Resolve)]
    [InlineData(false, false, AlertChange.None)]
    [InlineData(null, true, AlertChange.None)] // no evidence leaves things as they are
    [InlineData(null, false, AlertChange.None)]
    public void BR010_a_condition_has_at_most_one_active_alert(bool? abnormal, bool active, AlertChange expected) =>
        Assert.Equal(expected, AlertRules.Next(abnormal, active));

    [Theory]
    [InlineData(0, true)]
    [InlineData(19.9, true)]
    [InlineData(20, false)]
    [InlineData(20.1, false)]
    [InlineData(100, false)]
    public void BR006_low_is_below_the_threshold(double battery, bool low) =>
        Assert.Equal(low, BatteryPolicy.IsLow(battery, Farm.DefaultLowBatteryPercent));

    [Fact]
    public void BR014_acknowledging_keeps_the_first_time_even_after_resolution()
    {
        var alert = Alert.LowBattery(1, Noon);

        Assert.True(alert.Acknowledge(Noon.AddMinutes(1)));
        Assert.Null(alert.ResolvedAt);
        Assert.False(alert.Acknowledge(Noon.AddMinutes(2)));
        alert.Resolve(Noon.AddMinutes(3));
        Assert.False(alert.Acknowledge(Noon.AddMinutes(4)));

        Assert.Equal((Noon.AddMinutes(1), Noon.AddMinutes(3)), (alert.AcknowledgedAt, alert.ResolvedAt));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(99, 1440)]
    public void AC017_1_thresholds_can_be_set_to_either_end_of_their_ranges(int battery, int minutes)
    {
        var farm = new Farm("Farm", "UTC", "test");

        Assert.True(farm.ChangeThresholds(battery, minutes));

        Assert.Equal((battery, minutes, 1), (farm.LowBatteryPercent, farm.OfflineMinutes, farm.Version));
        Assert.False(farm.ChangeThresholds(battery, minutes)); // nothing new
        Assert.Equal(1, farm.Version);
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(100, 15)]
    [InlineData(20, 0)]
    [InlineData(20, 1441)]
    public void AC017_2_thresholds_outside_their_ranges_are_refused(int battery, int minutes)
    {
        var farm = new Farm("Farm", "UTC", "test");

        Assert.Throws<ArgumentOutOfRangeException>(() => farm.ChangeThresholds(battery, minutes));
        Assert.Equal((20, 15, 0), (farm.LowBatteryPercent, farm.OfflineMinutes, farm.Version));
    }
}
