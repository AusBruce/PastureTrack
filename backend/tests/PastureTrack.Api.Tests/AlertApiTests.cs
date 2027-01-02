using System.Net;
using System.Text.Json;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>FR-013: the list and acknowledgement.</summary>
public sealed class AlertApiTests : AlertFixture
{
    private static string[] Values(JsonElement list, string property) =>
        [.. list.GetProperty("items").EnumerateArray().Select(a => a.GetProperty(property).GetString()!)];

    [Fact]
    public async Task AC013_1_2_alerts_are_listed_newest_first_with_their_subjects_and_filtered()
    {
        await ReportAsync(Outside); // breach, LV-A
        await ReportAsync(Outside, battery: 5); // low battery, COL-A
        await ReportAsync(Inside, battery: 5); // breach resolved
        var battery = (await AlertsAsync(AlertType.LowBattery))[0].Id;
        Assert.Equal(HttpStatusCode.OK, (await AcknowledgeAsync(battery)).StatusCode);
        Clock.Now = Clock.Now.AddMinutes(30);
        await Monitor.CheckAsync(Token); // COL-A and COL-C offline

        var all = await GetJsonAsync("/api/v1/alerts");
        Assert.Equal(["Offline", "Offline", "LowBattery", "BoundaryBreach"], Values(all, "type"));
        Assert.Equal(["Open", "Open", "Acknowledged", "Resolved"], Values(all, "status"));
        Assert.Equal((4, "Australia/Melbourne"),
            (all.GetProperty("totalCount").GetInt32(), all.GetProperty("timeZone").GetString()));
        var breach = all.GetProperty("items")[3].GetProperty("subject");
        Assert.Equal(("Livestock", A, "LV-A"), (breach.GetProperty("kind").GetString(),
            breach.GetProperty("id").GetInt64(), breach.GetProperty("identifier").GetString()));
        var collar = all.GetProperty("items")[2].GetProperty("subject");
        Assert.Equal(("Device", "COL-A"),
            (collar.GetProperty("kind").GetString(), collar.GetProperty("identifier").GetString()));

        Assert.Equal(["Offline", "Offline"], Values(await GetJsonAsync("/api/v1/alerts?status=open"), "type"));
        Assert.Equal(["LowBattery"], Values(await GetJsonAsync("/api/v1/alerts?status=Acknowledged"), "type"));
        Assert.Equal(["BoundaryBreach"], Values(await GetJsonAsync("/api/v1/alerts?status=Resolved"), "type"));
        Assert.Equal(3, Values(await GetJsonAsync("/api/v1/alerts?status=Active"), "type").Length);
        Assert.Equal(["LowBattery"], Values(await GetJsonAsync("/api/v1/alerts?type=lowbattery"), "type"));

        var second = await GetJsonAsync("/api/v1/alerts?pageSize=3&page=2");
        Assert.Equal(["BoundaryBreach"], Values(second, "type"));
        Assert.Equal(4, second.GetProperty("totalCount").GetInt32());
    }

    [Theory]
    [InlineData("type=Fire", "type")]
    [InlineData("type=0", "type")]
    [InlineData("status=Closed", "status")]
    [InlineData("page=0", "page")]
    [InlineData("pageSize=101", "pageSize")]
    public async Task A_request_that_cannot_be_read_names_the_field(string query, string field)
    {
        using var response = await Client.GetAsync(new Uri($"/api/v1/alerts?{query}", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    [Trait("Rule", "BR-014")]
    public async Task AC013_3_4_acknowledging_records_the_time_once_and_resolves_nothing()
    {
        await ReportAsync(Outside);
        var id = (await AlertsAsync())[0].Id;
        var revision = await RevisionAsync();
        Clock.Now = Clock.Now.AddMinutes(1);
        var first = Clock.Now;

        Assert.Equal(HttpStatusCode.OK, (await AcknowledgeAsync(id)).StatusCode);
        Clock.Now = Clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await AcknowledgeAsync(id)).StatusCode);

        var alert = (await AlertsAsync())[0];
        Assert.Equal((first, null), (alert.AcknowledgedAt, alert.ResolvedAt));
        Assert.Equal(revision + 1, await RevisionAsync());

        // Still the one active episode; it resolves by its condition and keeps the acknowledgement.
        await ReportAsync(Outside);
        await ReportAsync(Inside);
        alert = Assert.Single(await AlertsAsync());
        Assert.Equal((first, Clock.Now), (alert.AcknowledgedAt, alert.ResolvedAt));
        Assert.Equal(HttpStatusCode.OK, (await AcknowledgeAsync(id)).StatusCode);
    }

    [Fact]
    public async Task Q19_a_resolved_alert_that_was_never_acknowledged_cannot_be()
    {
        await ReportAsync(Outside);
        await ReportAsync(Inside);
        var revision = await RevisionAsync();

        await ProblemAsync(await AcknowledgeAsync((await AlertsAsync())[0].Id),
            HttpStatusCode.Conflict, "urn:pasturetrack:problem:alert-resolved");

        Assert.Null((await AlertsAsync())[0].AcknowledgedAt);
        Assert.Equal(revision, await RevisionAsync());
        await ProblemAsync(await AcknowledgeAsync(999),
            HttpStatusCode.NotFound, "urn:pasturetrack:problem:alert-not-found");
    }

    [Fact]
    public async Task Acknowledgement_and_resolution_at_once_keep_both_facts_consistent()
    {
        await ReportAsync(Outside);
        var id = (await AlertsAsync())[0].Id;
        Clock.Now = Clock.Now.AddMinutes(1);

        var acknowledge = Task.Run(() => AcknowledgeAsync(id), Token);
        var resolve = Task.Run(() => IngestAsync(Reading("COL-A", Clock.Now, Inside)), Token);
        await Task.WhenAll(acknowledge, resolve);

        var alert = Assert.Single(await AlertsAsync());
        Assert.NotNull(alert.ResolvedAt);
        // Whichever came first: acknowledged then resolved, or refused because it had already resolved.
        var status = (await acknowledge).StatusCode;
        Assert.Equal(alert.AcknowledgedAt is null ? HttpStatusCode.Conflict : HttpStatusCode.OK, status);
    }
}

/// <summary>FR-017 against real SQLite.</summary>
public sealed class ThresholdSettingsTests : AlertFixture
{
    [Fact]
    public async Task AC017_1_the_defaults_are_served_with_their_ranges()
    {
        var settings = await GetJsonAsync("/api/v1/settings/thresholds");

        Assert.Equal((20, 15, 0), (settings.GetProperty("lowBatteryPercent").GetInt32(),
            settings.GetProperty("offlineMinutes").GetInt32(), settings.GetProperty("version").GetInt32()));
        Assert.Equal(99, settings.GetProperty("lowBatteryRange").GetProperty("maximum").GetInt32());
        Assert.Equal(1440, settings.GetProperty("offlineRange").GetProperty("maximum").GetInt32());
    }

    [Fact]
    public async Task AC017_3_new_thresholds_judge_every_collar_at_once_without_rewriting_readings()
    {
        await ReportAsync(Inside, "COL-A", battery: 30);
        await ReportAsync(Inside, "COL-C", battery: 10);
        var readings = (await ReadingsAsync()).Select(r => (r.Id, r.BatteryPercent)).ToList();
        Clock.Now = Clock.Now.AddMinutes(5);
        var revision = await RevisionAsync();

        // Stricter: COL-A is now low, and both have been silent too long.
        Assert.Equal(HttpStatusCode.OK, (await SaveThresholdsAsync(40, 2, 0)).StatusCode);
        Assert.Equal(
            [(AlertType.LowBattery, ColA), (AlertType.LowBattery, ColC), (AlertType.Offline, ColA),
                (AlertType.Offline, ColC)],
            await ActiveAsync());
        Assert.True(await RevisionAsync() > revision);

        // Looser: they resolve, and nothing is opened twice.
        Assert.Equal(HttpStatusCode.OK, (await SaveThresholdsAsync(5, 60, 1)).StatusCode);
        Assert.Empty(await ActiveAsync());
        Assert.Equal(4, (await AlertsAsync()).Count);
        Assert.Equal(readings, (await ReadingsAsync()).Select(r => (r.Id, r.BatteryPercent)).ToList());

        var held = await GetJsonAsync("/api/v1/settings/thresholds");
        Assert.Equal((5, 60, 2), (held.GetProperty("lowBatteryPercent").GetInt32(),
            held.GetProperty("offlineMinutes").GetInt32(), held.GetProperty("version").GetInt32()));

        // Later readings are judged by the stored values.
        await ReportAsync(Inside, "COL-A", battery: 4.9);
        Assert.Equal([(AlertType.LowBattery, ColA)], await ActiveAsync());
    }

    [Theory]
    [InlineData("0", "15", "lowBatteryPercent")]
    [InlineData("100", "15", "lowBatteryPercent")]
    [InlineData("20.5", "15", "lowBatteryPercent")]
    [InlineData("null", "15", "lowBatteryPercent")]
    [InlineData("20", "0", "offlineMinutes")]
    [InlineData("20", "1441", "offlineMinutes")]
    public async Task AC017_2_a_value_out_of_range_is_refused_by_field(string battery, string offline, string field)
    {
        using var content = new StringContent(
            $"{{\"lowBatteryPercent\":{battery},\"offlineMinutes\":{offline},\"version\":0}}",
            System.Text.Encoding.UTF8, "application/json");

        using var response = await Client.PutAsync(
            new Uri("/api/v1/settings/thresholds", UriKind.Relative), content, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal([field], body.RootElement.GetProperty("errors").EnumerateObject().Select(e => e.Name));
        Assert.Equal(0, (await GetJsonAsync("/api/v1/settings/thresholds")).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task A_change_made_from_old_values_is_refused_even_when_two_arrive_at_once()
    {
        var responses = await Task.WhenAll(
            Task.Run(() => SaveThresholdsAsync(25, 20, 0), Token),
            Task.Run(() => SaveThresholdsAsync(35, 30, 0), Token));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        await ProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "urn:pasturetrack:problem:version-conflict");
        Assert.Equal(1, (await GetJsonAsync("/api/v1/settings/thresholds")).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Saving_the_same_values_writes_nothing()
    {
        var revision = await RevisionAsync();

        Assert.Equal(HttpStatusCode.OK, (await SaveThresholdsAsync(20, 15, 0)).StatusCode);

        Assert.Equal(revision, await RevisionAsync());
        Assert.Empty(await AlertsAsync()); // not even the collars that are due: the monitor does that
    }
}
