namespace PastureTrack.Domain;

/// <summary>A GPS collar and its latest health. Never deleted.</summary>
public sealed class Device
{
    public const int LabelMaxLength = 100;

    private Device()
    {
    }

    public Device(long farmId, string deviceIdentifier, string? label = null)
    {
        var parsed = BusinessIdentifier.Parse(deviceIdentifier);
        FarmId = farmId;
        DeviceIdentifier = parsed.Value;
        NormalisedIdentifier = parsed.Normalised;
        Label = Text.Optional(label, nameof(label), LabelMaxLength);
    }

    public long Id { get; private set; }

    public long FarmId { get; private set; }

    public string DeviceIdentifier { get; private set; } = "";

    public string NormalisedIdentifier { get; private set; } = "";

    public string? Label { get; private set; }

    public double? LastBatteryPercent { get; private set; }

    public double? LastLatitude { get; private set; }

    public double? LastLongitude { get; private set; }

    public DateTime? LastRecordedAt { get; private set; }

    public DateTime? LastReceivedAt { get; private set; }

    public int Version { get; private set; }

    /// <summary>Records receipt of a reading; battery and position advance only if it is newer.</summary>
    public void RecordReading(Telemetry reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (LastReceivedAt is null || reading.ReceivedAt > LastReceivedAt)
        {
            LastReceivedAt = reading.ReceivedAt;
        }

        if (LastRecordedAt >= reading.RecordedAt)
        {
            return;
        }

        LastRecordedAt = reading.RecordedAt;
        LastBatteryPercent = reading.BatteryPercent;
        LastLatitude = reading.Latitude;
        LastLongitude = reading.Longitude;
    }
}
