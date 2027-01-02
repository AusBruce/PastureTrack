using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Alerts;

/// <summary>
/// The active alerts of some subjects, and what one transaction does to them. It is read and written
/// under the write lock, so no other evaluation can open a second alert in between; the unique indexes
/// are the final guard (BR-010).
/// </summary>
internal sealed class AlertLedger
{
    private readonly PastureTrackDbContext _context;
    private readonly Dictionary<(AlertType Type, long Subject), Alert> _active;
    private readonly List<Alert> _raised = [];

    private AlertLedger(PastureTrackDbContext context, Dictionary<(AlertType, long), Alert> active)
    {
        _context = context;
        _active = active;
    }

    public static async Task<AlertLedger> OpenAsync(
        PastureTrackDbContext context,
        IReadOnlyCollection<long> animals,
        IReadOnlyCollection<long> devices,
        CancellationToken cancellationToken)
    {
        var active = await context.Alerts
            .Where(a => a.ResolvedAt == null
                && ((a.LivestockId != null && animals.Contains(a.LivestockId.Value))
                    || (a.DeviceId != null && devices.Contains(a.DeviceId.Value))))
            .ToListAsync(cancellationToken);
        return new AlertLedger(context, active.ToDictionary(a => (a.Type, (a.LivestockId ?? a.DeviceId)!.Value)));
    }

    /// <summary>
    /// Applies one piece of evidence about one subject: an animal for a breach, otherwise a collar.
    /// </summary>
    public void Judge(AlertType type, long subject, bool? abnormal, DateTime now)
    {
        var held = _active.GetValueOrDefault((type, subject));
        switch (AlertRules.Next(abnormal, held is not null))
        {
            case AlertChange.Raise:
                var alert = type switch
                {
                    AlertType.BoundaryBreach => Alert.BoundaryBreach(subject, now),
                    AlertType.LowBattery => Alert.LowBattery(subject, now),
                    _ => Alert.Offline(subject, now),
                };
                _active[(type, subject)] = alert;
                _raised.Add(alert);
                break;
            case AlertChange.Resolve:
                held!.Resolve(now);
                _active.Remove((type, subject));
                break;
        }
    }

    /// <summary>
    /// Saves everything pending. Resolutions go first: each frees the one active place its subject has,
    /// which a new episode in the same transaction may need.
    /// </summary>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        await _context.SaveChangesAsync(cancellationToken);
        if (_raised.Count == 0)
        {
            return;
        }

        _context.Alerts.AddRange(_raised);
        _raised.Clear();
        await _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Whether anything was raised or resolved that has not been saved.</summary>
    public bool Pending => _raised.Count > 0 || _context.ChangeTracker.Entries<Alert>().Any(e => e.State == EntityState.Modified);
}
