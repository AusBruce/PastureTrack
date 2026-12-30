namespace PastureTrack.Domain;

/// <summary>One reading from a collar. Appended, attributed once and never changed.</summary>
public sealed class Telemetry
{
    private Telemetry()
    {
    }

    public Telemetry(long deviceId, long? livestockId, GeoCoordinate position, double batteryPercent,
        DateTime recordedAt, DateTime receivedAt)
    {
        DeviceId = deviceId;
        LivestockId = livestockId;
        Latitude = position.Latitude;
        Longitude = position.Longitude;
        BatteryPercent = batteryPercent is >= 0 and <= 100
            ? batteryPercent
            : throw new ArgumentOutOfRangeException(nameof(batteryPercent));
        RecordedAt = Utc.Required(recordedAt, nameof(recordedAt));
        ReceivedAt = Utc.Required(receivedAt, nameof(receivedAt));
    }

    public long Id { get; private set; }

    public long DeviceId { get; private set; }

    public long? LivestockId { get; private set; }

    public double Latitude { get; private set; }

    public double Longitude { get; private set; }

    public double BatteryPercent { get; private set; }

    public DateTime RecordedAt { get; private set; }

    public DateTime ReceivedAt { get; private set; }
}
