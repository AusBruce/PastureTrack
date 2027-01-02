using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Live;

/// <summary>An animal's new position, as a live view needs it.</summary>
public sealed record LivePosition(
    long Id, double Latitude, double Longitude, DateTime RecordedAt, bool IsStale, long Revision);

/// <summary>
/// What one transaction changes that an open page might show. It is gathered as the changes are saved
/// and handed on only if the transaction commits.
/// </summary>
public sealed class LiveChanges
{
    private readonly Dictionary<long, LivePosition> _positions = [];

    public bool Alerts { get; private set; }

    /// <summary>Collars, assignments, animals, paddocks or thresholds.</summary>
    public bool Records { get; private set; }

    public IReadOnlyCollection<LivePosition> Positions => _positions.Values;

    public string? DataSetId { get; private set; }

    /// <summary>The farm's revision as this transaction leaves it, if it read the farm.</summary>
    public long? Revision { get; private set; }

    public bool Any => Alerts || Records || _positions.Count > 0;

    /// <summary>Call before saving, while the entries still say what is about to change.</summary>
    internal void Gather(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries())
        {
            if (entry.Entity is Farm farm)
            {
                (DataSetId, Revision) = (farm.DataSetId, farm.LiveRevision);
            }

            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            switch (entry.Entity)
            {
                case Alert:
                    Alerts = true;
                    break;
                case Domain.Telemetry:
                    break; // history only; the collar it updates says the rest
                case Farm:
                    // The revision moves with every change; only an edit of the thresholds is news.
                    Records |= entry.Property(nameof(Farm.Version)).IsModified;
                    break;
                case Domain.Livestock animal
                    when entry.State == EntityState.Modified
                        && entry.Property(nameof(Domain.Livestock.LastLocationRecordedAt)).IsModified
                        && animal is { LastLatitude: { } latitude, LastLongitude: { } longitude, LastLocationRecordedAt: { } at }:
                    _positions[animal.Id] = new LivePosition(
                        animal.Id, latitude, longitude, at, animal.LocationStale, animal.LiveRevision);
                    break;
                default:
                    Records = true;
                    break;
            }
        }
    }
}
