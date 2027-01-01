namespace PastureTrack.Domain.Tests;

public sealed class TelemetryValidationTests
{
    private static readonly DateTime Now = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(60);

    private static TelemetryReading Reading(
        string? device = "COL-1", double latitude = -37, double longitude = 145, double battery = 50,
        DateTime? at = null) => new(device, latitude, longitude, battery, at ?? Now);

    private static TelemetryRejection? Check(TelemetryReading reading) =>
        TelemetryValidation.Check(reading, Now, Tolerance);

    [Theory]
    [InlineData(-90, -180, 0)]
    [InlineData(90, 180, 100)]
    [InlineData(0, 0, 19.9)]
    [Trait("Rule", "BR-008")]
    public void The_limits_of_position_and_battery_are_accepted(double latitude, double longitude, double battery) =>
        Assert.Null(Check(Reading(latitude: latitude, longitude: longitude, battery: battery)));

    [Theory]
    [InlineData(-90.000001, 0)]
    [InlineData(90.000001, 0)]
    [InlineData(0, -180.000001)]
    [InlineData(0, 180.000001)]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public void A_position_off_the_globe_or_not_a_number_is_refused(double latitude, double longitude) =>
        Assert.Equal(TelemetryRejection.InvalidPosition, Check(Reading(latitude: latitude, longitude: longitude)));

    [Theory]
    [InlineData(-0.1)]
    [InlineData(100.1)]
    [InlineData(double.NaN)]
    public void A_battery_outside_0_to_100_is_refused(double battery) =>
        Assert.Equal(TelemetryRejection.InvalidBattery, Check(Reading(battery: battery)));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("123456789012345678901234567890123456789012345678901")]
    public void A_missing_or_over_long_identifier_is_refused(string? device) =>
        Assert.Equal(TelemetryRejection.InvalidIdentifier, Check(Reading(device)));

    [Fact]
    public void A_time_that_is_not_utc_or_not_set_is_refused()
    {
        Assert.Equal(TelemetryRejection.InvalidTime, Check(Reading(at: DateTime.SpecifyKind(Now, DateTimeKind.Local))));
        Assert.Equal(TelemetryRejection.InvalidTime, Check(Reading(at: DateTime.SpecifyKind(Now, DateTimeKind.Unspecified))));
        Assert.Equal(TelemetryRejection.InvalidTime, Check(Reading(at: DateTime.SpecifyKind(default, DateTimeKind.Utc))));
    }

    [Fact]
    [Trait("Rule", "BR-008")]
    public void A_recorded_time_may_lead_the_server_by_the_tolerance_and_no_more()
    {
        Assert.Null(Check(Reading(at: Now + Tolerance)));
        Assert.Equal(TelemetryRejection.FutureTime, Check(Reading(at: Now + Tolerance + TimeSpan.FromTicks(1))));
        Assert.Null(Check(Reading(at: Now.AddYears(-1))));
    }
}

public sealed class LocationPolicyTests
{
    private static readonly DateTime Now = new(2030, 3, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Freshness = TimeSpan.FromMinutes(5);

    [Fact]
    [Trait("Rule", "BR-013")]
    public void A_position_is_current_up_to_exactly_the_threshold()
    {
        Assert.True(LocationPolicy.IsCurrent(Now - Freshness, Now, Freshness));
        Assert.False(LocationPolicy.IsCurrent(Now - Freshness - TimeSpan.FromTicks(1), Now, Freshness));
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public void A_late_upload_moves_the_marker_but_does_not_clear_the_stale_mark()
    {
        var animal = new Livestock(1, "LV-1", LivestockType.Cattle);

        Assert.True(animal.ApplyLocation(new(-37, 145), Now.AddHours(-2), 1, isCurrent: false));
        Assert.Equal((true, Now.AddHours(-2)), (animal.LocationStale, animal.LastLocationRecordedAt));

        Assert.True(animal.ApplyLocation(new(-37.1, 145), Now, 2));
        Assert.False(animal.LocationStale);
        Assert.False(animal.ApplyLocation(new(-36, 145), Now.AddMinutes(-1), 3, isCurrent: false));
        Assert.Equal((false, -37.1, 2L), (animal.LocationStale, animal.LastLatitude, animal.LiveRevision));
    }
}
