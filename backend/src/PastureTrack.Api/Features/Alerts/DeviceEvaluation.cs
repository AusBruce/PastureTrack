using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Alerts;

/// <summary>
/// Judges every collar from what is held about it now: silence (BR-007, A7, Q17) and battery (BR-006).
/// Run on a timer, because silence produces no event, and when the thresholds change.
/// </summary>
internal static class DeviceEvaluation
{
    /// <summary>Call inside a write transaction. Saves, and moves the revision only if something changed.</summary>
    public static async Task<bool> EvaluateAsync(
        PastureTrackDbContext context, Farm farm, DateTime now, CancellationToken cancellationToken)
    {
        var cutoff = ConnectivityPolicy.Cutoff(now, farm.OfflineMinutes);
        var collars = await (
            from d in context.Devices
            join worn in context.DeviceAssignments.Where(x => x.EndedAt == null) on d.Id equals worn.DeviceId into w
            from worn in w.DefaultIfEmpty()
            select new
            {
                d.Id,
                d.LastReceivedAt,
                d.LastBatteryPercent,
                AssignedAt = (DateTime?)worn.StartedAt,
                LivestockId = (long?)worn.LivestockId,
            }).AsNoTracking().ToListAsync(cancellationToken);

        var ledger = await AlertLedger.OpenAsync(context, [], [.. collars.Select(c => c.Id)], cancellationToken);
        var silentAnimals = new List<long>();
        foreach (var collar in collars)
        {
            var offline = ConnectivityPolicy.StatusOf(collar.LastReceivedAt, collar.AssignedAt, cutoff)
                == Connectivity.Offline;
            ledger.Judge(AlertType.Offline, collar.Id, offline, now);
            ledger.Judge(
                AlertType.LowBattery,
                collar.Id,
                collar.LastBatteryPercent is { } battery ? BatteryPolicy.IsLow(battery, farm.LowBatteryPercent) : null,
                now);
            if (offline && collar.LivestockId is { } animal)
            {
                silentAnimals.Add(animal);
            }
        }

        // BR-013: the position stays, marked as out of date.
        var unmarked = await context.Livestock
            .Where(l => silentAnimals.Contains(l.Id)
                && !l.LocationStale && l.LastLocationRecordedAt != null && l.ArchivedAt == null)
            .ToListAsync(cancellationToken);

        if (!ledger.Pending && unmarked.Count == 0)
        {
            return false;
        }

        var revision = farm.NextLiveRevision();
        foreach (var animal in unmarked)
        {
            animal.MarkLocationStale(revision);
        }

        await ledger.SaveAsync(cancellationToken);
        return true;
    }
}
