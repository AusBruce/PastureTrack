namespace PastureTrack.Domain.Tests;

public sealed class IdentifierTests
{
    [Theory]
    [InlineData("LV-0042")]
    [InlineData("  lv-0042 ")]
    [InlineData("Lv-0042\t")]
    [Trait("Rule", "BR-001")]
    [Trait("Rule", "BR-002")]
    public void Case_and_surrounding_spaces_do_not_distinguish_identifiers(string input)
    {
        Assert.Equal("LV-0042", BusinessIdentifier.Parse(input).Normalised);
        Assert.Equal(input.Trim(), new Livestock(1, input, LivestockType.Cattle).Identifier);
        Assert.Equal("LV-0042", new Device(1, input).NormalisedIdentifier);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456789012345678901234567890123456789012345678901")]
    public void An_empty_or_over_long_identifier_is_refused(string? input) =>
        Assert.Throws<ArgumentException>(() => BusinessIdentifier.Parse(input));
}

public sealed class LivestockEditTests
{
    [Fact]
    [Trait("Rule", "BR-001")]
    public void An_update_changes_name_and_type_only_and_counts_one_version()
    {
        var animal = new Livestock(1, "LV-0001", LivestockType.Cattle, "Bella");

        Assert.True(animal.Update("  Clover ", LivestockType.Sheep));

        Assert.Equal(("LV-0001", "Clover", LivestockType.Sheep, 1),
            (animal.Identifier, animal.Name, animal.Type, animal.Version));
        Assert.Equal(0, animal.LiveRevision);
    }

    [Fact]
    public void Saving_the_same_values_does_not_move_the_version()
    {
        var animal = new Livestock(1, "LV-0001", LivestockType.Cattle, "Bella");

        Assert.False(animal.Update(" Bella ", LivestockType.Cattle));
        Assert.Equal(0, animal.Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void A_blank_name_clears_it(string? name)
    {
        var animal = new Livestock(1, "LV-0001", LivestockType.Cattle, "Bella");

        Assert.True(animal.Update(name, LivestockType.Cattle));
        Assert.Null(animal.Name);
    }

    [Fact]
    public void An_invalid_update_changes_nothing()
    {
        var animal = new Livestock(1, "LV-0001", LivestockType.Cattle, "Bella");

        Assert.Throws<ArgumentException>(() => animal.Update(new string('n', 101), LivestockType.Sheep));
        Assert.Throws<ArgumentOutOfRangeException>(() => animal.Update("Clover", (LivestockType)9));
        Assert.Equal(("Bella", LivestockType.Cattle, 0), (animal.Name, animal.Type, animal.Version));
    }

    [Fact]
    public void An_archived_animal_cannot_be_edited()
    {
        var animal = new Livestock(1, "LV-0001", LivestockType.Cattle, "Bella");
        animal.Archive(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.Throws<InvalidOperationException>(() => animal.Update("Clover", LivestockType.Cattle));
        Assert.Equal("Bella", animal.Name);
    }
}

public sealed class DeviceEditTests
{
    private static readonly DateTime At = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static Telemetry Reading(DateTime at, double battery = 80) =>
        new(1, null, new GeoCoordinate(-37, 145), battery, at, at);

    [Fact]
    [Trait("Rule", "BR-002")]
    public void A_new_collar_knows_nothing_but_what_the_user_entered()
    {
        var device = new Device(1, " COL-1 ", "  Spare  ");

        Assert.Equal(("COL-1", "COL-1", "Spare", 0),
            (device.DeviceIdentifier, device.NormalisedIdentifier, device.Label, device.Version));
        Assert.Null(device.LastBatteryPercent);
        Assert.Null(device.LastLatitude);
        Assert.Null(device.LastLongitude);
        Assert.Null(device.LastRecordedAt);
        Assert.Null(device.LastReceivedAt);
    }

    [Fact]
    [Trait("Rule", "BR-002")]
    public void An_update_changes_the_label_only_and_counts_one_version()
    {
        var device = new Device(1, "COL-1", "Spare");
        device.RecordReading(Reading(At));

        Assert.True(device.UpdateLabel("  North mob "));

        Assert.Equal(("COL-1", "North mob", 1), (device.DeviceIdentifier, device.Label, device.Version));
        Assert.Equal((80d, -37d, 145d, At, At),
            (device.LastBatteryPercent, device.LastLatitude, device.LastLongitude, device.LastRecordedAt, device.LastReceivedAt));
    }

    [Fact]
    public void Saving_the_same_label_does_not_move_the_version()
    {
        var device = new Device(1, "COL-1", "Spare");

        Assert.False(device.UpdateLabel(" Spare "));
        Assert.Equal(0, device.Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_label_clears_it(string? label)
    {
        var device = new Device(1, "COL-1", "Spare");

        Assert.True(device.UpdateLabel(label));
        Assert.Null(device.Label);
    }

    [Fact]
    public void A_label_holds_a_hundred_characters_and_a_longer_one_changes_nothing()
    {
        var device = new Device(1, "COL-1", "Spare");

        Assert.Throws<ArgumentException>(() => device.UpdateLabel(new string('n', 101)));
        Assert.Equal(("Spare", 0), (device.Label, device.Version));
        Assert.True(device.UpdateLabel($" {new string('n', 100)} "));
        Assert.Equal(100, device.Label!.Length);
    }

    [Fact]
    public void A_reading_never_moves_the_version()
    {
        var device = new Device(1, "COL-1");

        device.RecordReading(Reading(At));
        device.RecordReading(Reading(At.AddMinutes(5), 79));

        Assert.Equal((79d, 0), (device.LastBatteryPercent, device.Version));
    }
}

public sealed class AssignmentTests
{
    private static readonly DateTime Start = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    [Trait("Rule", "BR-004")]
    public void A_reading_at_a_changeover_belongs_to_the_new_wearer()
    {
        var changeover = Start.AddHours(2);
        var before = new DeviceAssignment(1, 42, Start);
        before.End(changeover);
        DeviceAssignment[] history = [before, new(1, 77, changeover)];

        Assert.Equal(42, DeviceAssignment.WearerAt(history, changeover.AddSeconds(-1)));
        Assert.Equal(77, DeviceAssignment.WearerAt(history, changeover));
        Assert.Null(DeviceAssignment.WearerAt(history, Start.AddSeconds(-1)));
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public void A_reading_between_two_wearers_belongs_to_neither()
    {
        var first = new DeviceAssignment(1, 42, Start.AddHours(8));
        first.End(Start.AddHours(12));
        DeviceAssignment[] history = [first, new(1, 77, Start.AddHours(13))];

        long? At(int hour, int minute) => DeviceAssignment.WearerAt(history, Start.AddHours(hour).AddMinutes(minute));

        Assert.Equal(new long?[] { 42, null, 77, 77 }, new[] { At(11, 55), At(12, 30), At(13, 0), At(13, 5) });
    }

    [Fact]
    public void An_assignment_ends_once_and_after_it_starts()
    {
        var assignment = new PaddockAssignment(1, 1, Start);

        Assert.Throws<ArgumentException>(() => assignment.End(Start));
        assignment.End(Start.AddDays(1));
        Assert.Throws<InvalidOperationException>(() => assignment.End(Start.AddDays(2)));
    }

    [Fact]
    [Trait("Rule", "BR-012")]
    public void A_local_time_is_refused() =>
        Assert.Throws<ArgumentException>(() => new DeviceAssignment(1, 1, DateTime.Now));
}

public sealed class HealthPolicyTests
{
    [Theory]
    [InlineData(19.9, true)]
    [InlineData(20, false)]
    [InlineData(20.1, false)]
    [Trait("Rule", "BR-006")]
    public void Battery_is_low_only_below_the_threshold(double level, bool expected) =>
        Assert.Equal(expected, BatteryPolicy.IsLow(level, Farm.DefaultLowBatteryPercent));

    [Theory]
    [InlineData(899, false)]
    [InlineData(900, false)]
    [InlineData(901, true)]
    [Trait("Rule", "BR-007")]
    public void A_device_is_offline_only_after_more_than_fifteen_minutes(int silentSeconds, bool expected)
    {
        var now = new DateTime(2027, 1, 1, 1, 0, 0, DateTimeKind.Utc);

        Assert.Equal(expected,
            ConnectivityPolicy.IsOffline(now.AddSeconds(-silentSeconds), now, Farm.DefaultOfflineMinutes));
    }

    [Theory]
    [InlineData(899, Connectivity.Online)]
    [InlineData(900, Connectivity.Online)]
    [InlineData(901, Connectivity.Offline)]
    [Trait("Rule", "BR-007")]
    public void Connectivity_is_judged_by_the_time_of_receipt(int silentSeconds, Connectivity expected)
    {
        var now = new DateTime(2027, 1, 1, 1, 0, 0, DateTimeKind.Utc);
        var cutoff = ConnectivityPolicy.Cutoff(now, Farm.DefaultOfflineMinutes);

        Assert.Equal(expected, ConnectivityPolicy.StatusOf(now.AddSeconds(-silentSeconds), now.AddDays(-1), cutoff));
        Assert.Equal(expected, ConnectivityPolicy.StatusOf(now.AddSeconds(-silentSeconds), null, cutoff));
    }

    [Theory]
    [InlineData(null, Connectivity.AwaitingFirstSignal)]
    [InlineData(900, Connectivity.AwaitingFirstSignal)]
    [InlineData(901, Connectivity.Offline)]
    [Trait("Rule", "BR-007")]
    public void A_collar_that_never_reported_is_measured_from_its_assignment(int? assignedSeconds, Connectivity expected)
    {
        var now = new DateTime(2027, 1, 1, 1, 0, 0, DateTimeKind.Utc);
        DateTime? assignedAt = assignedSeconds is { } seconds ? now.AddSeconds(-seconds) : null;

        Assert.Equal(expected, ConnectivityPolicy.StatusOf(
            null, assignedAt, ConnectivityPolicy.Cutoff(now, Farm.DefaultOfflineMinutes)));
    }
}

public sealed class LatestStateTests
{
    private static readonly DateTime Noon = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    [Trait("Rule", "BR-013")]
    public void An_older_position_never_replaces_a_newer_one()
    {
        var animal = new Livestock(1, "LV-1", LivestockType.Sheep);
        animal.ApplyLocation(new GeoCoordinate(-36.7, 144.2), Noon, 1);
        animal.MarkLocationStale(2);

        var applied = animal.ApplyLocation(new GeoCoordinate(-36.8, 144.3), Noon.AddMinutes(-1), 3);

        Assert.False(applied);
        Assert.Equal(-36.7, animal.LastLatitude);
        Assert.True(animal.LocationStale);
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public void A_collar_change_makes_a_held_location_stale_without_counting_as_a_user_edit()
    {
        var animal = new Livestock(1, "LV-1", LivestockType.Sheep);
        animal.ApplyLocation(new GeoCoordinate(-36.7, 144.2), Noon, 1);

        animal.RecordCollarChange(2);

        Assert.Equal((true, 2L, -36.7, 0), (animal.LocationStale, animal.LiveRevision, animal.LastLatitude, animal.Version));
    }

    [Fact]
    public void A_collar_change_stamps_an_animal_that_has_no_location()
    {
        var animal = new Livestock(1, "LV-1", LivestockType.Sheep);

        animal.RecordCollarChange(3);

        Assert.Equal((false, 3L), (animal.LocationStale, animal.LiveRevision));
    }

    [Fact]
    public void Q19_an_alert_that_resolved_unacknowledged_cannot_be_acknowledged()
    {
        var alert = Alert.Offline(1, Noon);
        alert.Resolve(Noon.AddMinutes(1));

        Assert.Throws<InvalidOperationException>(() => alert.Acknowledge(Noon.AddMinutes(2)));
        Assert.Null(alert.AcknowledgedAt);
    }

    [Fact]
    public void Archiving_keeps_the_first_time_stales_the_location_and_never_restores()
    {
        var at = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var animal = new Livestock(1, "LV-1", LivestockType.Cattle);
        animal.ApplyLocation(new GeoCoordinate(-37, 145), at.AddHours(-1), 1);

        animal.Archive(at, 2);
        animal.Archive(at.AddDays(1), 3);

        Assert.Equal((at, true, 2L, 0), (animal.ArchivedAt, animal.LocationStale, animal.LiveRevision, animal.Version));
        Assert.Throws<InvalidOperationException>(() => animal.Update("x", LivestockType.Sheep));
    }

    [Fact]
    [Trait("Rule", "BR-014")]
    public void Acknowledging_an_alert_does_not_resolve_it()
    {
        var alert = Alert.Offline(1, Noon);

        alert.Acknowledge(Noon.AddMinutes(1));

        Assert.NotNull(alert.AcknowledgedAt);
        Assert.Null(alert.ResolvedAt);
    }
}
