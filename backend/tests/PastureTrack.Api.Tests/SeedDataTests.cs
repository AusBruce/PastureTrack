using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Seeding;
using PastureTrack.Domain;

namespace PastureTrack.Api.Tests;

/// <summary>One seeded database, read by every test in the class.</summary>
public sealed class SeededFarm : IAsyncLifetime
{
    // Far from today, so that nothing can pass by reading the real clock.
    public static readonly DateTime Now = new(2031, 7, 9, 3, 4, 5, DateTimeKind.Utc);

    private readonly TestDatabase _database = new();

    public IReadOnlyList<Livestock> Livestock { get; private set; } = [];
    public IReadOnlyList<Device> Devices { get; private set; } = [];
    public IReadOnlyList<Paddock> Paddocks { get; private set; } = [];
    public IReadOnlyList<DeviceAssignment> Collaring { get; private set; } = [];
    public IReadOnlyList<PaddockAssignment> Grazing { get; private set; } = [];
    public IReadOnlyList<Telemetry> Readings { get; private set; } = [];
    public IReadOnlyList<Alert> Alerts { get; private set; } = [];
    public bool SecondRunSeeded { get; private set; }
    public int ForeignKeyProblems { get; private set; }

    public async ValueTask InitializeAsync()
    {
        await _database.MigrateAsync();
        Assert.True(await _database.SeedAsync(Now));
        SecondRunSeeded = await _database.SeedAsync(Now.AddHours(1));

        await using var context = _database.Context();
        Livestock = await context.Livestock.AsNoTracking().ToListAsync();
        Devices = await context.Devices.AsNoTracking().ToListAsync();
        Paddocks = await context.Paddocks.AsNoTracking().ToListAsync();
        Collaring = await context.DeviceAssignments.AsNoTracking().ToListAsync();
        Grazing = await context.PaddockAssignments.AsNoTracking().ToListAsync();
        Readings = await context.Telemetry.AsNoTracking().ToListAsync();
        Alerts = await context.Alerts.AsNoTracking().ToListAsync();
        ForeignKeyProblems = (await context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pragma_foreign_key_check")
            .ToListAsync()).Single();
    }

    public ValueTask DisposeAsync()
    {
        _database.Dispose();
        return ValueTask.CompletedTask;
    }
}

public sealed class SeedDataTests(SeededFarm farm) : IClassFixture<SeededFarm>
{
    [Fact]
    public void There_are_at_least_500_active_animals_and_a_second_run_changes_nothing()
    {
        Assert.Equal(520, farm.Livestock.Count(a => a.ArchivedAt is null));
        Assert.Equal(532, farm.Livestock.Count);
        Assert.Equal(510, farm.Devices.Count);
        Assert.Equal(8, farm.Paddocks.Count);
        Assert.False(farm.SecondRunSeeded);
    }

    [Fact]
    public void Relationships_are_valid_and_cover_the_unassigned_cases()
    {
        var activeCollars = farm.Collaring.Where(a => a.EndedAt is null).ToList();
        var activeAnimals = farm.Livestock.Where(a => a.ArchivedAt is null).Select(a => a.Id).ToHashSet();

        Assert.Equal(0, farm.ForeignKeyProblems);
        Assert.Equal(490, activeCollars.Count);
        Assert.Equal(72, farm.Collaring.Count - activeCollars.Count);
        Assert.All(activeCollars, a => Assert.Contains(a.LivestockId, activeAnimals));
        Assert.Equal(30, activeAnimals.Count - activeCollars.Count);
        Assert.Equal(20, farm.Devices.Count - activeCollars.Count);
        Assert.Equal(500, farm.Grazing.Count(a => a.EndedAt is null));
    }

    [Fact]
    [Trait("Rule", "BR-007")]
    [Trait("Rule", "BR-006")]
    public void Device_health_is_measured_from_the_injected_clock()
    {
        var reporting = farm.Devices.Where(d => d.LastReceivedAt is not null).ToList();

        Assert.Equal(5, farm.Devices.Count - reporting.Count); // awaiting first signal
        Assert.Equal(35, reporting.Count(d => ConnectivityPolicy.IsOffline(d.LastReceivedAt!.Value, SeededFarm.Now, 15)));
        Assert.Equal(5, reporting.Count(d => d.LastReceivedAt == SeededFarm.Now.AddMinutes(-15)));
        Assert.Equal(30, reporting.Count(d => d.LastBatteryPercent < 20));
        Assert.Equal(5, reporting.Count(d => d.LastBatteryPercent == 20));
    }

    [Fact]
    [Trait("Rule", "BR-012")]
    public void No_reading_or_event_is_in_the_future()
    {
        Assert.InRange(farm.Readings.Count, 5000, 10000);
        // At most three hours of silence plus 50 minutes of history.
        Assert.InRange(farm.Readings.Min(r => r.RecordedAt), SeededFarm.Now.AddMinutes(-230), SeededFarm.Now);
        Assert.All(farm.Readings, r => Assert.True(r.RecordedAt <= SeededFarm.Now && r.ReceivedAt <= SeededFarm.Now));
        Assert.All(farm.Alerts, a => Assert.True(
            a.RaisedAt <= SeededFarm.Now && (a.AcknowledgedAt ?? a.RaisedAt) <= SeededFarm.Now
            && (a.ResolvedAt ?? a.RaisedAt) <= SeededFarm.Now));
    }

    [Fact]
    [Trait("Rule", "BR-004")]
    public void Every_reading_is_attributed_to_the_animal_wearing_the_collar_at_the_time()
    {
        var byCollar = farm.Collaring.ToLookup(a => a.DeviceId);

        Assert.All(farm.Readings, r =>
            Assert.Equal(DeviceAssignment.WearerAt(byCollar[r.DeviceId], r.RecordedAt), r.LivestockId));
        // Collars that changed hands have readings for both wearers.
        Assert.Equal(60, farm.Readings.GroupBy(r => r.DeviceId)
            .Count(g => g.Select(r => r.LivestockId).Distinct().Count() == 2));
    }

    [Fact]
    [Trait("Rule", "BR-013")]
    public void Latest_state_agrees_with_the_telemetry()
    {
        var latest = farm.Readings.GroupBy(r => r.DeviceId).ToDictionary(g => g.Key, g => g.MaxBy(r => r.RecordedAt)!);
        Assert.All(farm.Devices.Where(d => latest.ContainsKey(d.Id)), d =>
        {
            Assert.Equal(latest[d.Id].RecordedAt, d.LastRecordedAt);
            Assert.Equal(latest[d.Id].BatteryPercent, d.LastBatteryPercent);
        });

        var animals = farm.Livestock.ToDictionary(a => a.Id);
        Assert.All(farm.Collaring.Where(a => a.EndedAt is null), worn =>
        {
            var animal = animals[worn.LivestockId];
            var reading = latest[worn.DeviceId];
            var device = farm.Devices.Single(d => d.Id == worn.DeviceId);
            Assert.Equal(reading.RecordedAt, animal.LastLocationRecordedAt);
            Assert.Equal(reading.Latitude, animal.LastLatitude);
            Assert.Equal(ConnectivityPolicy.IsOffline(device.LastReceivedAt!.Value, SeededFarm.Now, 15),
                animal.LocationStale);
        });
    }

    [Fact]
    public void Only_animals_with_a_breach_alert_are_outside_their_paddock()
    {
        var boundaries = farm.Paddocks.ToDictionary(p => p.Id, p => p.Boundary());
        var assigned = farm.Grazing.Where(a => a.EndedAt is null).ToDictionary(a => a.LivestockId, a => a.PaddockId);

        var outside = farm.Livestock
            .Where(a => a.ArchivedAt is null && a.LastLatitude is not null && assigned.ContainsKey(a.Id))
            .Where(a => !Contains(boundaries[assigned[a.Id]], a.LastLatitude!.Value, a.LastLongitude!.Value))
            .Select(a => a.Id).Order();

        Assert.Equal(
            farm.Alerts.Where(a => a.Type == AlertType.BoundaryBreach && a.ResolvedAt is null)
                .Select(a => a.LivestockId!.Value).Order(),
            outside);
    }

    [Fact]
    [Trait("Rule", "BR-014")]
    public void Alerts_match_device_conditions_and_include_each_state()
    {
        var open = farm.Alerts.Where(a => a.ResolvedAt is null).ToList();

        Assert.Equal(35, open.Count(a => a.Type == AlertType.Offline));
        Assert.Equal(30, open.Count(a => a.Type == AlertType.LowBattery));
        Assert.Equal(6, open.Count(a => a.Type == AlertType.BoundaryBreach));
        Assert.Contains(open, a => a.AcknowledgedAt is not null);
        Assert.Equal(12, farm.Alerts.Count - open.Count);
    }

    private static bool Contains(IReadOnlyList<GeoCoordinate> polygon, double latitude, double longitude)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var (a, b) = (polygon[i], polygon[j]);
            if ((a.Latitude > latitude) != (b.Latitude > latitude)
                && longitude < (b.Longitude - a.Longitude) * (latitude - a.Latitude) / (b.Latitude - a.Latitude) + a.Longitude)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}

public sealed class SeedSafetyTests
{
    [Fact]
    public async Task Seeding_never_touches_a_database_that_holds_data()
    {
        using var database = await new TestDatabase().MigrateAsync();
        await using (var context = database.Context())
        {
            context.Add(new Farm("My Farm", "Australia/Perth", "mine"));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.False(await database.SeedAsync(SeededFarm.Now));

        await using var after = database.Context();
        Assert.Equal("My Farm", (await after.Farms.SingleAsync(TestContext.Current.CancellationToken)).Name);
        Assert.Equal(0, await after.Livestock.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_failed_seed_leaves_nothing_behind()
    {
        using var database = await new TestDatabase().MigrateAsync();
        await using (var context = database.Context())
        {
            // Makes the run fail at the telemetry stage, after most rows have been written.
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER fail BEFORE INSERT ON Telemetry BEGIN SELECT RAISE(ABORT, 'forced'); END",
                TestContext.Current.CancellationToken);
        }

        await Assert.ThrowsAsync<DbUpdateException>(() => database.SeedAsync(SeededFarm.Now));

        await using var after = database.Context();
        Assert.Equal(0, await after.Farms.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await after.Livestock.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_seed_command_refuses_outside_Development()
    {
        using var factory = new ApiFactory();
        using var production = factory.WithWebHostBuilder(b => b.UseEnvironment("Production"));
        var host = new HostFacade(production.Services);

        var exitCode = await SeedCommand.RunAsync(host, TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.False(File.Exists(factory.DatabasePath)); // neither migrated nor seeded
    }

    private sealed class HostFacade(IServiceProvider services) : Microsoft.Extensions.Hosting.IHost
    {
        public IServiceProvider Services => services;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose()
        {
        }
    }
}

public sealed class StartupTests
{
    [Fact]
    public async Task Development_start_up_migrates_the_database_and_seeds_nothing()
    {
        using var factory = new ApiFactory();
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PastureTrackDbContext>();

        Assert.Empty(await database.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await database.Farms.CountAsync(TestContext.Current.CancellationToken));
    }
}
