using System.Net;
using System.Net.Http.Json;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>FR-011 against real SQLite.</summary>
[Trait("Rule", "BR-008")]
public sealed class BreachAlertTests : AlertFixture
{
    private (AlertType, long)[] Breaching => [(AlertType.BoundaryBreach, A)];

    [Fact]
    [Trait("Rule", "BR-010")]
    public async Task AC011_1_to_4_one_alert_per_episode_raised_outside_and_resolved_inside()
    {
        await ReportAsync(Inside);
        Assert.Empty(await AlertsAsync());

        await ReportAsync(Outside);
        var raisedAt = Clock.Now;
        await ReportAsync(Outside - 0.001);
        var raised = Assert.Single(await AlertsAsync());
        Assert.Equal((AlertType.BoundaryBreach, (long?)A, raisedAt), (raised.Type, raised.LivestockId, raised.RaisedAt));
        Assert.Null(raised.ResolvedAt);

        await ReportAsync(-37.01); // on the south fence (BR-009)
        Assert.Equal(Clock.Now, Assert.Single(await AlertsAsync()).ResolvedAt);

        await ReportAsync(Outside);
        var episodes = await AlertsAsync();
        Assert.Equal(2, episodes.Count);
        Assert.Equal(Breaching, await ActiveAsync());
    }

    [Fact]
    [Trait("Rule", "BR-010")]
    public async Task An_acknowledged_alert_is_still_active_and_blocks_a_second_one()
    {
        await ReportAsync(Outside);
        var id = Assert.Single(await AlertsAsync()).Id;
        Assert.Equal(HttpStatusCode.OK, (await AcknowledgeAsync(id)).StatusCode);

        await ReportAsync(Outside - 0.001);

        var alert = Assert.Single(await AlertsAsync());
        Assert.NotNull(alert.AcknowledgedAt);
        Assert.Null(alert.ResolvedAt);
    }

    [Fact]
    [Trait("Rule", "BR-006")]
    public async Task A_collar_that_falls_silent_keeps_its_breach_and_low_battery_alerts()
    {
        await ReportAsync(Outside, battery: 10);

        Clock.Now = Clock.Now.AddMinutes(16);
        Assert.True(await Monitor.CheckAsync(Token));

        var active = await ActiveAsync();
        Assert.Contains((AlertType.BoundaryBreach, A), active);
        Assert.Contains((AlertType.LowBattery, ColA), active);
        Assert.Contains((AlertType.Offline, ColA), active);
    }

    [Fact]
    public async Task A_batch_that_leaves_and_returns_records_the_whole_episode()
    {
        Clock.Now = Start.AddMinutes(3);

        await IngestAsync(
            Reading("COL-A", Start.AddMinutes(1), Outside), Reading("COL-A", Start.AddMinutes(2), Inside));

        var alert = Assert.Single(await AlertsAsync());
        Assert.Equal((Start.AddMinutes(3), Start.AddMinutes(3)), (alert.RaisedAt, alert.ResolvedAt!.Value));
    }

    [Theory]
    [InlineData(Outside)] // would raise
    [InlineData(Inside)] // would resolve
    public async Task AC011_5_a_stale_reading_changes_nothing(double latitude)
    {
        if (latitude == Inside)
        {
            await ReportAsync(Outside);
        }

        var before = await ActiveAsync();
        Clock.Now = Start.AddHours(1);

        await IngestAsync(Reading("COL-A", Start.AddMinutes(50), latitude));

        Assert.Equal(before, await ActiveAsync());
    }

    [Fact]
    public async Task AC011_5_a_reading_older_than_the_one_held_changes_nothing()
    {
        await ReportAsync(Outside);
        await ReportAsync(Outside);

        await IngestAsync(Reading("COL-A", Clock.Now.AddSeconds(-30), Inside));

        Assert.Equal(Breaching, await ActiveAsync());
    }

    [Fact]
    public async Task AC011_6_no_paddock_means_no_breach_and_unassigning_resolves_one()
    {
        await ReportAsync(Outside);
        Assert.Equal(Breaching, await ActiveAsync());

        var ended = await Client.PostAsJsonAsync(
            "/api/v1/paddock-assignments/end", new { assignmentIds = new[] { await PlacementAsync(A) } }, Token);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        Assert.Empty(await ActiveAsync());

        await ReportAsync(Outside);
        Assert.Empty(await ActiveAsync());
    }

    [Fact]
    public async Task AC008_6_a_redrawn_boundary_is_applied_to_the_last_position_without_moving_anyone()
    {
        await ReportAsync(Inside);
        var held = await AnimalAsync(A);

        Assert.Equal(HttpStatusCode.OK, (await RedrawAsync(south: -37.004, north: -37)).StatusCode);
        Assert.Equal(Breaching, await ActiveAsync());
        var after = await AnimalAsync(A);
        Assert.Equal(
            (held.LastLatitude, held.LastLocationRecordedAt), (after.LastLatitude, after.LastLocationRecordedAt));
        Assert.Single(await ReadingsAsync()); // nothing was made up

        Assert.Equal(HttpStatusCode.OK, (await RedrawAsync(south: -37.01, north: -37)).StatusCode);
        Assert.Empty(await ActiveAsync());
    }

    [Fact]
    public async Task AC008_6_a_stale_position_is_not_judged_against_a_new_boundary()
    {
        await ReportAsync(Inside);
        Clock.Now = Clock.Now.AddMinutes(6);

        await RedrawAsync(south: -37.004, north: -37);

        Assert.Empty(await AlertsAsync());
    }

    [Fact]
    public async Task AC009_5_reassignment_judges_the_animal_against_its_new_paddock()
    {
        var south = await AddPaddockAsync("South", south: -37.025, north: -37.015);
        await ReportAsync(Inside);

        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(A, south)).StatusCode);
        Assert.Equal(Breaching, await ActiveAsync());

        Clock.Now = Clock.Now.AddSeconds(1); // a period cannot be empty (BR-005)
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(A, await PaddockIdAsync())).StatusCode);
        Assert.Empty(await ActiveAsync());
        Assert.Single(await AlertsAsync());
    }

    [Fact]
    public async Task D7_removing_the_collar_keeps_the_breach_until_there_is_evidence()
    {
        await ReportAsync(Outside);
        var worn = (await GetJsonAsync($"/api/v1/livestock/{A}")).GetProperty("collar").GetProperty("assignmentId");

        var replaced = await Client.PostAsJsonAsync("/api/v1/device-assignments",
            new { livestockId = A, deviceId = ColB, replaceExisting = true, expectedAssignmentId = worn.GetInt64() }, Token);
        Assert.Equal(HttpStatusCode.Created, replaced.StatusCode);

        // The old collar no longer speaks for the animal.
        await ReportAsync(Inside, "COL-A");
        await RedrawAsync(south: -37.009, north: -37);
        Assert.Equal(Breaching, await ActiveAsync());

        await ReportAsync(Inside, "COL-B");
        Assert.Empty(await ActiveAsync());
    }

    [Fact]
    public async Task Archiving_resolves_the_breach_and_later_readings_do_not_bring_it_back()
    {
        await ReportAsync(Outside);
        var detail = await GetJsonAsync($"/api/v1/livestock/{A}");

        var archived = await Client.PostAsJsonAsync($"/api/v1/livestock/{A}/archive", new
        {
            version = detail.GetProperty("version").GetInt32(),
            expectedAssignmentId = detail.GetProperty("collar").GetProperty("assignmentId").GetInt64(),
            expectedPaddockId = await PaddockIdAsync(),
        }, Token);
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        Assert.Empty(await ActiveAsync());

        await ReportAsync(Outside);
        await RedrawAsync(south: -37.004, north: -37);
        Assert.Empty(await ActiveAsync());
    }

    [Fact]
    public async Task A_failure_to_record_the_alert_takes_the_reading_with_it()
    {
        await SqlAsync("""
            CREATE TRIGGER no_alerts BEFORE INSERT ON Alerts
            BEGIN SELECT RAISE(ABORT, 'no alerts'); END
            """);
        var revision = await RevisionAsync();
        Clock.Now = Start.AddMinutes(1);

        await Assert.ThrowsAnyAsync<Exception>(() => IngestAsync(Reading("COL-A", Clock.Now, Outside)));

        Assert.Empty(await ReadingsAsync());
        Assert.Null((await AnimalAsync(A)).LastLatitude);
        Assert.Equal(revision, await RevisionAsync());
    }

    [Fact]
    public async Task BR010_readings_delivered_at_once_open_one_alert()
    {
        Clock.Now = Start.AddMinutes(30);
        var senders = Enumerable.Range(1, 6).Select(i => Task.Run(
            () => IngestAsync(Reading("COL-A", Start.AddMinutes(29).AddSeconds(i), Outside)), Token));

        await Task.WhenAll(senders);

        Assert.Equal(Breaching, await ActiveAsync());
        Assert.Single(await AlertsAsync());
    }
}
