using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Features.Telemetry;
using PastureTrack.Api.Infrastructure.Simulation;

namespace PastureTrack.Api.Tests;

/// <summary>Waiting for work that a hosted service does on another thread.</summary>
internal static class Waiting
{
    public static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (!await condition())
        {
            await Task.Delay(1, limit.Token);
        }
    }
}

/// <summary>
/// Readings are kept for 24 hours. The hosted pass is taken out, as a moved clock fires every timer at once
/// and would clean behind a test's back; each test cleans when it means to.
/// </summary>
public abstract class RetentionFixture : TelemetryFixture
{
    protected override void Configure(IWebHostBuilder builder)
    {
        builder.UseSetting("Telemetry:RetentionHours", "24");
        builder.UseSetting("Telemetry:CleanupBatchSize", "2");
        if (!RunsOnItsTimer)
        {
            builder.ConfigureTestServices(services => services.Remove(services.Single(
                s => s.ServiceType == typeof(IHostedService) && s.ImplementationFactory is not null
                    && s.ImplementationFactory.Method.ReturnType == typeof(TelemetryRetention))));
        }
    }

    protected virtual bool RunsOnItsTimer => false;

    internal TelemetryRetention Retention => Host.Services.GetRequiredService<TelemetryRetention>();

    internal Task<int> CleanAsync() => Retention.CleanAsync(Token);

    internal async Task<int> CountAsync()
    {
        await using var context = Context();
        return await context.Telemetry.CountAsync(Token);
    }
}

public sealed class TelemetryRetentionTests : RetentionFixture
{
    [Fact]
    public async Task AReadingExactlyAsOldAsThePeriodIsKeptAndAnOlderOneRemoved()
    {
        await IngestAsync(
            Reading("COL-A", Start.AddHours(-24).AddSeconds(-1)),
            Reading("COL-A", Start.AddHours(-24)),
            Reading("COL-A", Start));

        Assert.Equal(1, await CleanAsync());

        Assert.Equal([Start.AddHours(-24), Start], (await ReadingsAsync()).Select(t => t.RecordedAt));
    }

    [Fact]
    public async Task TheNewestReadingOfEveryCollarStaysHoweverOld()
    {
        await IngestAsync(
            Reading("COL-A", Start),
            Reading("COL-B", Start.AddDays(-30)),
            Reading("COL-C", Start.AddDays(-10)),
            Reading("COL-C", Start.AddDays(-9)));

        Assert.Equal(1, await CleanAsync());

        Assert.Equal(
            [(ColB, Start.AddDays(-30)), (ColC, Start.AddDays(-9)), (ColA, Start)],
            (await ReadingsAsync()).Select(t => (t.DeviceId, t.RecordedAt)));
        Assert.Equal(0, await CleanAsync());
    }

    [Fact]
    public async Task AnAnimalKeepsItsLastPositionAfterItsCollarMovesOn()
    {
        // COL-A leaves the first animal, and reports unworn long enough for all of it to expire.
        await IngestAsync(Reading("COL-A", Start.AddMinutes(-10)), Reading("COL-A", Start.AddMinutes(-5)));
        await EndAssignmentAsync(ColA, Start.AddMinutes(-4));
        await IngestAsync(Reading("COL-A", Start));
        Clock.Now = Start.AddHours(48);
        await IngestAsync(Reading("COL-A", Clock.Now));

        Assert.Equal(2, await CleanAsync());

        Assert.Equal(
            [((long?)A, Start.AddMinutes(-5)), (null, Clock.Now)],
            (await ReadingsAsync()).Select(t => (t.LivestockId, t.RecordedAt)));
        var detail = await Client.GetFromJsonAsync<JsonElement>($"/api/v1/livestock/{A}", Token);
        Assert.Equal(Start.AddMinutes(-5), detail.GetProperty("lastLocation").GetProperty("recordedAt").GetDateTime());
        Assert.True(detail.GetProperty("lastLocation").GetProperty("isStale").GetBoolean());
    }

    [Fact]
    public async Task EverythingExpiredGoesOverAsManyBatchesAsItTakes()
    {
        await IngestAsync([.. Enumerable.Range(0, 7).Select(i => Reading("COL-A", Start.AddDays(-2).AddMinutes(i))),
            Reading("COL-A", Start)]);

        Assert.Equal(7, await CleanAsync()); // batches of two

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task BR004_AttributionAssignmentsAlertsAndCurrentStateAreLeftAlone()
    {
        // Outside the paddock two days ago, then still outside: a breach episode with old evidence.
        Clock.Now = Start.AddDays(-2);
        await IngestAsync(Reading("COL-A", Clock.Now, latitude: -37.02, battery: 5));
        Clock.Now = Start;
        await IngestAsync(Reading("COL-A", Start.AddMinutes(-1), latitude: -37.02, battery: 5),
            Reading("COL-C", Start.AddDays(-2)), Reading("COL-C", Start));
        var before = await SnapshotAsync();

        Assert.Equal(2, await CleanAsync());

        var after = await SnapshotAsync();
        Assert.Equal(before.Assignments, after.Assignments);
        Assert.Equal(before.Alerts, after.Alerts);
        Assert.NotEmpty(after.Alerts);
        Assert.Equal(before.Animals, after.Animals);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(
            before.Readings.Where(t => t.RecordedAt >= Start.AddHours(-24)), after.Readings);
    }

    [Fact]
    public async Task ExpiredReadingsAreFoundThroughTheCollarIndexWithoutReadingTheRest()
    {
        await using var connection = new SqliteConnection($"Data Source={Host.Services
            .GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Database:Path"]}");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN "
            + TelemetryRetention.DeleteExpiredSql.Replace("{0}", "'2030-01-01'", StringComparison.Ordinal)
                .Replace("{1}", "10", StringComparison.Ordinal);
        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Token))
        {
            while (await reader.ReadAsync(Token))
            {
                plan.Add(reader.GetString(3));
            }
        }

        Assert.Contains(plan, step => step.Contains("IX_Telemetry_LivestockId_RecordedAt", StringComparison.Ordinal));
        Assert.Contains(plan, step => step.StartsWith("SEARCH t USING", StringComparison.Ordinal)
            && step.Contains("IX_Telemetry_DeviceId_RecordedAt (DeviceId=? AND RecordedAt<?)", StringComparison.Ordinal));
        Assert.DoesNotContain(plan, step => step.StartsWith("SCAN t", StringComparison.Ordinal)
            || step.StartsWith("SCAN Telemetry", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OverThreeDaysOfReportingTheSimulatorNeverStopsAndStorageStaysBounded()
    {
        const int PerHour = 30; // one report every 120 seconds
        const int Limit = 2000; // under the 4,500 readings of the whole run, over a day of them
        using var host = Host.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Telemetry:CleanupBatchSize", "500");
            builder.UseSetting("Simulator:MaxStoredReadings", $"{Limit}");
        });
        using var client = host.CreateClient();
        var simulator = host.Services.GetRequiredService<TelemetrySimulator>();
        var retention = host.Services.GetRequiredService<TelemetryRetention>();

        simulator.Start(120);
        for (var cycle = 1; cycle <= 75 * PerHour; cycle++)
        {
            var expected = cycle * 2L; // COL-A and COL-C
            await Waiting.UntilAsync(() => Task.FromResult(simulator.State().AcceptedReadings >= expected));
            if (cycle % PerHour == 0)
            {
                await retention.CleanAsync(Token);
                Assert.InRange(await CountAsync(), 2, (24 * PerHour * 2) + 2);
            }

            Clock.Tick(TimeSpan.FromSeconds(120));
        }

        await Waiting.UntilAsync(() => Task.FromResult(simulator.State().AcceptedReadings >= (75 * PerHour * 2) + 2));
        await simulator.HaltAsync(Token);
        Assert.DoesNotContain(Logs.Entries, e => e.Level >= LogLevel.Warning
            && e.Message.StartsWith("The simulator", StringComparison.Ordinal));
        await using var context = Context();
        Assert.True(await context.Telemetry.MaxAsync(t => t.Id, Token) > 2 * Limit);
        Assert.All(await context.Telemetry.ToListAsync(Token), t => Assert.NotNull(t.LivestockId));
    }

    [Fact]
    public async Task AFullDatabaseMakesTheSimulatorWaitAndItReportsAgainOnceThereIsRoom()
    {
        await IngestAsync([.. Enumerable.Range(0, 4).Select(i => Reading("COL-A", Start.AddDays(-2).AddMinutes(i)))]);
        using var host = Host.WithWebHostBuilder(builder => builder.UseSetting("Simulator:MaxStoredReadings", "4"));
        using var client = host.CreateClient();
        var simulator = host.Services.GetRequiredService<TelemetrySimulator>();
        var retention = host.Services.GetRequiredService<TelemetryRetention>();
        int Waits() => Logs.Entries.Count(e => e.Message.StartsWith("The simulator is waiting", StringComparison.Ordinal));

        simulator.Start(120);
        await Waiting.UntilAsync(() => Task.FromResult(Waits() == 1));
        Clock.Tick(TimeSpan.FromSeconds(120));
        Clock.Tick(TimeSpan.FromSeconds(120));
        Assert.Equal((true, 0L), (simulator.State().Running, simulator.State().AcceptedReadings));
        Assert.Equal(4, await CountAsync());

        Assert.Equal(3, await retention.CleanAsync(Token));
        await Waiting.UntilAsync(() =>
        {
            Clock.Tick(TimeSpan.FromSeconds(120));
            return Task.FromResult(simulator.State().AcceptedReadings > 0);
        });
        Assert.True(simulator.State().Running);
        await simulator.HaltAsync(Token);
        Assert.Equal(1, Waits());
    }

    [Fact]
    public async Task TheDemonstrationFarmKeepsTheNewestReadingOfEveryCollarAndAnimalOnceAllIsOld()
    {
        using var database = await new TestDatabase().MigrateAsync();
        await database.SeedAsync(Start);
        await using var context = database.Context();
        var reporting = await context.Telemetry.Select(t => t.DeviceId).Distinct().CountAsync(Token);
        var all = await context.Telemetry.AsNoTracking().ToListAsync(Token);
        var expected = all.GroupBy(t => t.DeviceId).Select(g => g.MaxBy(t => t.RecordedAt)!.Id)
            .Union(all.Where(t => t.LivestockId != null).GroupBy(t => t.LivestockId)
                .Select(g => g.MaxBy(t => t.RecordedAt)!.Id))
            .Order()
            .ToList();

        var removed = await new TelemetryRetention(
                database.Runner(),
                new FixedTimeProvider(Start.AddHours(73)),
                Options.Create(new TelemetrySettings { RetentionHours = 24 }),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<TelemetryRetention>.Instance)
            .CleanAsync(Token);

        Assert.True(removed > 5000);
        Assert.Equal(expected, await context.Telemetry.OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(Token));
        Assert.True(expected.Count >= reporting);
    }

    private async Task<(List<string> Assignments, List<string> Alerts, List<string> Animals, long Revision,
        List<(long Id, long DeviceId, long? LivestockId, DateTime RecordedAt)> Readings)> SnapshotAsync()
    {
        await using var context = Context();
        return (
            [.. (await context.DeviceAssignments.OrderBy(a => a.Id).ToListAsync(Token))
                .Select(a => $"{a.Id} {a.DeviceId} {a.LivestockId} {a.StartedAt:O} {a.EndedAt:O}")],
            [.. (await context.Alerts.OrderBy(a => a.Id).ToListAsync(Token))
                .Select(a => $"{a.Id} {a.Type} {a.LivestockId} {a.DeviceId} {a.RaisedAt:O} {a.ResolvedAt:O}")],
            [.. (await context.Livestock.OrderBy(l => l.Id).ToListAsync(Token))
                .Select(l => $"{l.Id} {l.LastLatitude} {l.LastLongitude} {l.LastLocationRecordedAt:O} {l.LocationStale}")],
            await RevisionAsync(),
            (await ReadingsAsync()).Select(t => (t.Id, t.DeviceId, t.LivestockId, t.RecordedAt)).ToList());
    }
}

/// <summary>Without a period nothing is removed, which is how every database starts out.</summary>
public sealed class TelemetryKeptByDefaultTests : TelemetryFixture
{
    [Fact]
    public async Task NothingIsRemovedUnlessAPeriodIsConfigured()
    {
        await IngestAsync(Reading("COL-A", Start.AddDays(-400)), Reading("COL-A", Start));

        var removed = await Host.Services.GetRequiredService<TelemetryRetention>().CleanAsync(Token);

        Assert.Equal(0, removed);
        Assert.Equal(2, (await ReadingsAsync()).Count);
        Assert.Empty(Clock.Periods());
    }

    [Theory]
    [InlineData("Telemetry:RetentionHours", "-1")]
    [InlineData("Telemetry:CleanupIntervalMinutes", "0")]
    [InlineData("Telemetry:CleanupBatchSize", "10001")]
    public void ASettingOutOfRangeStopsTheServerFromStarting(string key, string value)
    {
        using var host = Host.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        Assert.Throws<OptionsValidationException>(() => host.CreateClient());
    }
}

/// <summary>The public demonstration is read-only and in Production: retention still runs there.</summary>
public sealed class TelemetryRetentionTimerTests : RetentionFixture
{
    protected override bool RunsOnItsTimer => true;

    protected override void Configure(IWebHostBuilder builder)
    {
        base.Configure(builder);
        builder.UseEnvironment("Production");
    }

    [Fact]
    public async Task ItRunsOnItsTimerOnAReadOnlyServer()
    {
        await Waiting.UntilAsync(() => Task.FromResult(Clock.Periods().Contains(TimeSpan.FromMinutes(10))));
        await IngestAsync(Reading("COL-A", Start.AddDays(-2)), Reading("COL-A", Start));

        Clock.Tick(TimeSpan.FromMinutes(10));

        await Waiting.UntilAsync(async () => await CountAsync() == 1);
    }
}
