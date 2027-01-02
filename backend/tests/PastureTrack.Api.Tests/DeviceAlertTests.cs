using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>FR-012 against real SQLite.</summary>
public sealed class DeviceAlertTests : AlertFixture
{
    private (AlertType, long)[] LowA => [(AlertType.LowBattery, ColA)];

    [Theory]
    [Trait("Rule", "BR-006")]
    [InlineData(0, true)]
    [InlineData(19.9, true)]
    [InlineData(20, false)]
    [InlineData(20.1, false)]
    [InlineData(100, false)]
    public async Task AC012_1_a_battery_below_the_threshold_raises_an_alert(double battery, bool low)
    {
        await ReportAsync(Inside, battery: battery);

        Assert.Equal(low ? LowA : [], await ActiveAsync());
    }

    [Fact]
    [Trait("Rule", "BR-010")]
    public async Task AC012_2_one_episode_while_low_resolved_by_recovery_and_a_new_one_after()
    {
        await ReportAsync(Inside, battery: 10);
        await ReportAsync(Inside, battery: 9);
        Assert.Single(await AlertsAsync());

        await ReportAsync(Inside, battery: 20);
        Assert.Equal(Clock.Now, Assert.Single(await AlertsAsync()).ResolvedAt);

        await ReportAsync(Inside, battery: 19);
        Assert.Equal(2, (await AlertsAsync()).Count);
    }

    [Theory]
    [InlineData(5, 90)] // an old good battery cannot resolve
    [InlineData(90, 5)] // nor an old bad one raise
    public async Task A_late_older_reading_does_not_judge_the_battery(double newest, double older)
    {
        await ReportAsync(Inside, battery: newest);
        var before = await ActiveAsync();

        await IngestAsync(Reading("COL-A", Clock.Now.AddSeconds(-30), battery: older));

        Assert.Equal(before, await ActiveAsync());
        Assert.Equal(newest, (await CollarAsync(ColA)).LastBatteryPercent);
    }

    [Fact]
    [Trait("Rule", "BR-007")]
    public async Task AC012_3_silence_for_longer_than_the_threshold_is_offline()
    {
        await ReportAsync(Inside, "COL-A");
        await ReportAsync(Inside, "COL-C");
        var lastHeard = (await CollarAsync(ColA)).LastReceivedAt!.Value;
        var revision = await RevisionAsync();

        Clock.Now = lastHeard.AddMinutes(15);
        Assert.False(await Monitor.CheckAsync(Token));
        Assert.Empty(await AlertsAsync());
        Assert.Equal(revision, await RevisionAsync());

        Clock.Now = lastHeard.AddMinutes(15).AddSeconds(1);
        Assert.True(await Monitor.CheckAsync(Token));
        Assert.Equal([(AlertType.Offline, ColA)], await ActiveAsync());
        var animal = await AnimalAsync(A);
        Assert.True(animal.LocationStale); // BR-013
        Assert.Equal(Inside, animal.LastLatitude);
        Assert.Equal(revision + 1, await RevisionAsync());

        Assert.False(await Monitor.CheckAsync(Token)); // one episode, and nothing to write
        Assert.Equal(revision + 1, await RevisionAsync());
    }

    [Fact]
    [Trait("Rule", "BR-007")]
    public async Task A7_a_collar_never_heard_from_is_measured_from_when_it_was_put_on()
    {
        // COL-A and COL-C went on a day ago; COL-B is on nothing and awaits its first signal.
        Assert.True(await Monitor.CheckAsync(Token));

        Assert.Equal([(AlertType.Offline, ColA), (AlertType.Offline, ColC)], await ActiveAsync());
        Assert.Empty(await AlertsAsync(AlertType.LowBattery)); // no reading, no battery to judge
    }

    [Fact]
    public async Task A_collar_that_has_reported_is_still_watched_once_taken_off()
    {
        await ReportAsync(Inside, "COL-B");
        Clock.Now = Clock.Now.AddMinutes(16);

        await Monitor.CheckAsync(Token);

        Assert.Contains((AlertType.Offline, ColB), await ActiveAsync());
    }

    [Fact]
    public async Task AC012_4_a_delayed_upload_ends_the_offline_episode_without_freshening_the_location()
    {
        await Monitor.CheckAsync(Token);
        Clock.Now = Start.AddHours(1);

        await IngestAsync(Reading("COL-A", Start.AddMinutes(10), Inside, battery: 12));

        Assert.Equal([(AlertType.LowBattery, ColA), (AlertType.Offline, ColC)], await ActiveAsync());
        Assert.True((await AnimalAsync(A)).LocationStale);

        // Both conditions can hold at once.
        Clock.Now = Clock.Now.AddMinutes(16);
        await Monitor.CheckAsync(Token);
        Assert.Contains((AlertType.Offline, ColA), await ActiveAsync());
        Assert.Contains((AlertType.LowBattery, ColA), await ActiveAsync());
    }

    [Fact]
    public async Task Offline_animals_keep_an_existing_breach()
    {
        await ReportAsync(Outside);
        Clock.Now = Clock.Now.AddMinutes(20);

        await Monitor.CheckAsync(Token);

        Assert.Contains((AlertType.BoundaryBreach, A), await ActiveAsync());
        Assert.Contains((AlertType.Offline, ColA), await ActiveAsync());
    }

    [Fact]
    public async Task Checks_and_readings_at_once_leave_one_consistent_alert_per_collar()
    {
        Clock.Now = Start.AddMinutes(1);
        var work = Enumerable.Range(0, 8).Select(i => Task.Run(
            async () =>
            {
                if (i % 2 == 0)
                {
                    await Monitor.CheckAsync(Token);
                }
                else
                {
                    await IngestAsync(Reading("COL-A", Start.AddSeconds(i), Inside));
                }
            }, Token));

        await Task.WhenAll(work);

        // COL-A was heard from, whichever came first; COL-C never was.
        Assert.Equal([(AlertType.Offline, ColC)], await ActiveAsync());
        var offline = (await AlertsAsync(AlertType.Offline)).Where(a => a.DeviceId == ColA).ToList();
        Assert.True(offline.Count <= 1);
        Assert.All(offline, a => Assert.NotNull(a.ResolvedAt));
    }

    [Fact]
    public async Task The_monitor_checks_at_start_and_on_each_tick_and_outlives_a_failure()
    {
        await SqlAsync("""
            CREATE TRIGGER no_alerts BEFORE INSERT ON Alerts
            BEGIN SELECT RAISE(ABORT, 'no alerts'); END
            """);
        using var monitor = ActivatorUtilities.CreateInstance<AlertMonitor>(Host.Services);

        await monitor.StartAsync(Token);
        await UntilAsync(() => Task.FromResult(Logs.Entries.Any(e => e.Message.Contains("Checking collars"))));
        Assert.Equal([TimeSpan.FromSeconds(30)], Clock.Periods());
        Assert.Empty(await AlertsAsync());

        await SqlAsync("DROP TRIGGER no_alerts");
        Clock.Tick(TimeSpan.FromSeconds(30));
        await UntilAsync(async () => (await AlertsAsync()).Count == 2);

        await monitor.StopAsync(Token);
        Assert.Empty(Clock.Periods());
    }

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!await condition())
        {
            await Task.Delay(20, limit.Token);
        }
    }
}
