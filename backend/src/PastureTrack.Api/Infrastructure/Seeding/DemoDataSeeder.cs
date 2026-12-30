using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Seeding;

/// <summary>
/// Writes the Willow Creek Farm demonstration data in one transaction, into an empty database only.
/// Quantities and choices are fixed; times are relative to a single instant from the clock.
/// </summary>
public sealed class DemoDataSeeder(SqliteTransactionRunner transactions, TimeProvider clock)
{
    public const string FarmName = "Willow Creek Farm";

    private const int RandomSeed = 20260;

    private const int ActiveAnimals = 520;
    private const int ArchivedAnimals = 12;
    private const int Collars = 510;
    private const int AssignedCollars = 490; // collar n is worn by animal n
    private const int RotatedCollars = 60; // handed on by one animal to the next
    private const int SpareReportingCollars = 15; // unassigned but switched on; the last 5 never reported
    private const int ReadingsPerCollar = 11;
    private const int ReadingIntervalMinutes = 5;

    /// <summary>Seeds an empty database. Returns false, changing nothing, if it already holds data.</summary>
    public Task<bool> SeedAsync(CancellationToken cancellationToken = default)
    {
        // One instant for the whole run, to the second.
        var ticks = clock.GetUtcNow().UtcTicks;
        var now = new DateTime(ticks - ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

        return transactions.RunAsync((database, token) => SeedAsync(database, now, token), cancellationToken);
    }

    private static async Task<bool> SeedAsync(
        PastureTrackDbContext database, DateTime now, CancellationToken cancellationToken)
    {
        // Checked inside the write transaction, so two seed runs cannot both find it empty.
        if (await database.Farms.AnyAsync(cancellationToken)
            || await database.Livestock.AnyAsync(cancellationToken)
            || await database.Devices.AnyAsync(cancellationToken))
        {
            return false;
        }

        var random = new Random(RandomSeed);
        var layout = new DemoFarmLayout(random);

        var farm = new Farm(FarmName, "Australia/Melbourne", Guid.NewGuid().ToString("N"));
        database.Add(farm);
        await database.SaveChangesAsync(cancellationToken);

        var animals = Enumerable.Range(0, ActiveAnimals + ArchivedAnimals)
            .Select(i => new Livestock(farm.Id, $"LV-{i + 1:0000}",
                i % 5 < 3 ? LivestockType.Cattle : LivestockType.Sheep,
                i % 40 == 0 ? $"Willow {i / 40 + 1}" : null))
            .ToArray();
        var collars = Enumerable.Range(0, Collars)
            .Select(i => new Device(farm.Id, $"COL-{1001 + i}"))
            .ToArray();
        var paddocks = DemoFarmLayout.PaddockNames
            .Select((name, i) => new Paddock(farm.Id, name, layout.Boundary(i)))
            .ToArray();
        database.AddRange(animals);
        database.AddRange(collars);
        database.AddRange(paddocks);
        await database.SaveChangesAsync(cancellationToken);

        var started = now.AddDays(-90);
        var rotatedAt = now.AddMinutes(-30);
        var archivedAt = now.AddDays(-45);

        var wearing = new List<DeviceAssignment>();
        for (var i = 0; i < AssignedCollars; i++)
        {
            if (i < RotatedCollars)
            {
                var before = new DeviceAssignment(collars[(i + 1) % RotatedCollars].Id, animals[i].Id, started);
                before.End(rotatedAt);
                wearing.Add(before);
                wearing.Add(new DeviceAssignment(collars[i].Id, animals[i].Id, rotatedAt));
            }
            else
            {
                wearing.Add(new DeviceAssignment(collars[i].Id, animals[i].Id, started));
            }
        }

        // Animal i grazes paddock i mod 8; some have none.
        var placed = new List<PaddockAssignment>();
        for (var i = 0; i < ActiveAnimals; i++)
        {
            if (i % 26 != 25)
            {
                placed.Add(new PaddockAssignment(paddocks[i % paddocks.Length].Id, animals[i].Id, started));
            }
        }

        // Animals that have left the herd keep their history.
        for (var n = 0; n < ArchivedAnimals; n++)
        {
            var animal = animals[ActiveAnimals + n];
            var collarHistory = new DeviceAssignment(collars[AssignedCollars + n].Id, animal.Id, started);
            var paddockHistory = new PaddockAssignment(paddocks[n % paddocks.Length].Id, animal.Id, started);
            collarHistory.End(archivedAt);
            paddockHistory.End(archivedAt);
            animal.Archive(archivedAt);
            wearing.Add(collarHistory);
            placed.Add(paddockHistory);
        }

        database.AddRange(wearing);
        database.AddRange(placed);

        var revision = farm.NextLiveRevision();
        var wearingByCollar = wearing.ToLookup(a => a.DeviceId);
        var animalIndex = animals.Select((a, i) => (a.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var grazing = animals.Select(_ => (U: Fraction(random), V: Fraction(random))).ToArray();
        var readings = new List<Telemetry>();
        var alerts = new List<Alert>();

        for (var c = 0; c < AssignedCollars + SpareReportingCollars; c++)
        {
            var collar = collars[c];
            var offline = c is >= 100 and < 135;
            var lowBattery = c is >= 100 and < 105 or >= 200 and < 225;
            var silence = TimeSpan.FromSeconds(c switch
            {
                >= 100 and < 135 => random.Next(16 * 60, 180 * 60), // offline
                >= 135 and < 140 => 15 * 60, // exactly the threshold: still online (BR-007)
                _ => random.Next(0, 300),
            });
            var battery = c switch
            {
                >= 225 and < 230 => 20d, // exactly the threshold: not low (BR-006)
                _ when lowBattery => Math.Round(3 + random.NextDouble() * 16.5, 1),
                _ => random.Next(25, 101),
            };
            var breaching = c is >= 300 and < 306;
            var lastAt = now - silence;
            DateTime? lowSince = null;

            for (var k = ReadingsPerCollar - 1; k >= 0; k--) // oldest first
            {
                var recordedAt = lastAt.AddMinutes(-k * ReadingIntervalMinutes);
                var level = Math.Round(Math.Min(100, battery + k * (lowBattery ? 0.6 : 0.1)), 1);
                var wearerId = DeviceAssignment.WearerAt(wearingByCollar[collar.Id], recordedAt);

                GeoCoordinate position;
                if (wearerId is { } id)
                {
                    var a = animalIndex[id];
                    var paddock = a % paddocks.Length;
                    if (breaching && k < 2)
                    {
                        paddock = (paddock + 1) % paddocks.Length;
                    }

                    position = layout.PointIn(paddock,
                        grazing[a].U + Jitter(random), grazing[a].V + Jitter(random));
                }
                else
                {
                    position = layout.PointIn(0, 0.05 + Jitter(random), 0.05 + Jitter(random)); // yards
                }

                var reading = new Telemetry(collar.Id, wearerId, position, level, recordedAt, recordedAt);
                readings.Add(reading);
                collar.RecordReading(reading);

                // Only the collar an animal wears now moves its current position.
                if (wearingByCollar[collar.Id].Any(x => x.EndedAt is null && x.Covers(recordedAt)))
                {
                    animals[animalIndex[wearerId!.Value]].ApplyLocation(position, recordedAt, revision);
                }

                if (BatteryPolicy.IsLow(level, farm.LowBatteryPercent))
                {
                    lowSince ??= recordedAt;
                }

                if (breaching && k == 1)
                {
                    alerts.Add(Alert.BoundaryBreach(animals[c].Id, recordedAt));
                }
            }

            if (c < AssignedCollars && lowSince is { } since)
            {
                alerts.Add(Alert.LowBattery(collar.Id, since));
            }

            if (offline)
            {
                animals[c].MarkLocationStale(revision);
                alerts.Add(Alert.Offline(collar.Id, lastAt.AddMinutes(farm.OfflineMinutes).AddSeconds(1)));
            }
        }

        // Every third open episode has been seen but not fixed (BR-014).
        foreach (var alert in alerts.Where((_, i) => i % 3 == 0))
        {
            alert.Acknowledge(alert.RaisedAt + (now - alert.RaisedAt) / 2);
        }

        // Closed episodes, for history.
        for (var n = 0; n < 12; n++)
        {
            var raisedAt = now.AddDays(-1 - n);
            var alert = n % 2 == 0
                ? Alert.LowBattery(collars[400 + n].Id, raisedAt)
                : Alert.Offline(collars[400 + n].Id, raisedAt);
            if (n % 4 < 2)
            {
                alert.Acknowledge(raisedAt.AddMinutes(10));
            }

            alert.Resolve(raisedAt.AddHours(3));
            alerts.Add(alert);
        }

        database.AddRange(readings);
        database.AddRange(alerts);
        await database.SaveChangesAsync(cancellationToken);
        return true;
    }

    // Kept away from the edges, so that a jittered point stays inside its paddock.
    private static double Fraction(Random random) => 0.12 + random.NextDouble() * 0.76;

    private static double Jitter(Random random) => (random.NextDouble() - 0.5) * 0.06;
}
