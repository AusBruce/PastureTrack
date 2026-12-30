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
    /// BR-014: acknowledging does not resolve. The first acknowledgement is kept. Acknowledging a
    /// resolved alert is not supported until open question Q19 is decided.
    /// </summary>
    public void Acknowledge(DateTime at)
    {
        if (ResolvedAt is not null)
        {
            throw new NotSupportedException("Acknowledging a resolved alert is undecided (Q19).");
        }

        AcknowledgedAt ??= Utc.Required(at, nameof(at));
    }

    public void Resolve(DateTime at) => ResolvedAt ??= Utc.Required(at, nameof(at));
}
