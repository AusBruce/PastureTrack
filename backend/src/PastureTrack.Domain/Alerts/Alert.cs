namespace PastureTrack.Domain;

public enum AlertType
{
    LowBattery,
    Offline,
    BoundaryBreach,
}

/// <summary>One abnormal episode. A breach is about an animal; the other types are about a collar.</summary>
public sealed class Alert
{
    private Alert()
    {
    }

    private Alert(AlertType type, long? livestockId, long? deviceId, DateTime raisedAt)
    {
        Type = type;
        LivestockId = livestockId;
        DeviceId = deviceId;
        RaisedAt = Utc.Required(raisedAt, nameof(raisedAt));
    }

    public long Id { get; private set; }

    public AlertType Type { get; private set; }

    public long? LivestockId { get; private set; }

    public long? DeviceId { get; private set; }

    public DateTime RaisedAt { get; private set; }

    public DateTime? AcknowledgedAt { get; private set; }

    public DateTime? ResolvedAt { get; private set; }

    public static Alert LowBattery(long deviceId, DateTime raisedAt) =>
        new(AlertType.LowBattery, null, deviceId, raisedAt);

    public static Alert Offline(long deviceId, DateTime raisedAt) =>
        new(AlertType.Offline, null, deviceId, raisedAt);

    public static Alert BoundaryBreach(long livestockId, DateTime raisedAt) =>
        new(AlertType.BoundaryBreach, livestockId, null, raisedAt);

    /// <summary>
    /// BR-014: acknowledging does not resolve. The first acknowledgement is kept, and repeating it
    /// changes nothing. An alert that resolved without one can no longer be given one (Q19).
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool Acknowledge(DateTime at)
    {
        if (AcknowledgedAt is not null)
        {
            return false;
        }

        if (ResolvedAt is not null)
        {
            throw new InvalidOperationException("A resolved alert cannot be acknowledged.");
        }

        AcknowledgedAt = Utc.Required(at, nameof(at));
        return true;
    }

    public void Resolve(DateTime at) => ResolvedAt ??= Utc.Required(at, nameof(at));
}
