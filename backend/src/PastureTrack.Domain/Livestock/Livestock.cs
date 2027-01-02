namespace PastureTrack.Domain;

public enum LivestockType
{
    Cattle,
    Sheep,
}

/// <summary>An animal and its latest known location. Archived, never deleted.</summary>
public sealed class Livestock
{
    public const int NameMaxLength = 100;

    private Livestock()
    {
    }

    public Livestock(long farmId, string identifier, LivestockType type, string? name = null)
    {
        var parsed = BusinessIdentifier.Parse(identifier);
        FarmId = farmId;
        Identifier = parsed.Value;
        NormalisedIdentifier = parsed.Normalised;
        Type = Enum.IsDefined(type) ? type : throw new ArgumentOutOfRangeException(nameof(type));
        Name = Text.Optional(name, nameof(name), NameMaxLength);
    }

    public long Id { get; private set; }

    public long FarmId { get; private set; }

    public string Identifier { get; private set; } = "";

    public string NormalisedIdentifier { get; private set; } = "";

    public LivestockType Type { get; private set; }

    public string? Name { get; private set; }

    public DateTime? ArchivedAt { get; private set; }

    public double? LastLatitude { get; private set; }

    public double? LastLongitude { get; private set; }

    public DateTime? LastLocationRecordedAt { get; private set; }

    public bool LocationStale { get; private set; }

    public long LiveRevision { get; private set; }

    public int Version { get; private set; }

    /// <summary>
    /// Replaces what a user may edit; the identifier never changes (AC-019.3). The version counts
    /// user edits only, and moves only when something is different.
    /// </summary>
    public bool Update(string? name, LivestockType type)
    {
        if (ArchivedAt is not null)
        {
            throw new InvalidOperationException("An archived animal cannot be edited.");
        }

        var newName = Text.Optional(name, nameof(name), NameMaxLength);
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        if (string.Equals(newName, Name, StringComparison.Ordinal) && type == Type)
        {
            return false;
        }

        Name = newName;
        Type = type;
        Version++;
        return true;
    }

    /// <summary>
    /// Takes the animal out of the herd. The first time is kept and nothing is restored (Q11).
    /// A held location no longer says where the animal is (BR-013).
    /// </summary>
    public void Archive(DateTime at) => ArchivedAt ??= Utc.Required(at, nameof(at));

    /// <summary>As above, as a change that live views must see.</summary>
    public void Archive(DateTime at, long liveRevision)
    {
        Utc.Required(at, nameof(at));
        if (ArchivedAt is not null)
        {
            return;
        }

        ArchivedAt = at;
        LocationStale = LastLocationRecordedAt is not null;
        LiveRevision = liveRevision;
    }

    /// <summary>
    /// Applies a position only if it is newer than the one held. The stale mark clears only when the
    /// position is also recent enough to be current (BR-013): a late upload moves the marker, not the mark.
    /// </summary>
    public bool ApplyLocation(
        GeoCoordinate position, DateTime recordedAt, long liveRevision, bool isCurrent = true)
    {
        Utc.Required(recordedAt, nameof(recordedAt));
        if (LastLocationRecordedAt >= recordedAt)
        {
            return false;
        }

        LastLatitude = position.Latitude;
        LastLongitude = position.Longitude;
        LastLocationRecordedAt = recordedAt;
        LocationStale = !isCurrent;
        LiveRevision = liveRevision;
        return true;
    }

    /// <summary>Stamps a change of paddock for live views. The animal has not moved.</summary>
    public void RecordPaddockChange(long liveRevision) => LiveRevision = liveRevision;

    /// <summary>
    /// A collar was put on or taken off. A held location no longer says where the animal is now
    /// (BR-013), and what is shown about the animal has changed either way.
    /// </summary>
    public void RecordCollarChange(long liveRevision)
    {
        LocationStale = LastLocationRecordedAt is not null;
        LiveRevision = liveRevision;
    }

    /// <summary>Keeps the last location and marks it as out of date (BR-013).</summary>
    public void MarkLocationStale(long liveRevision)
    {
        if (LastLocationRecordedAt is not null)
        {
            LocationStale = true;
            LiveRevision = liveRevision;
        }
    }
}
