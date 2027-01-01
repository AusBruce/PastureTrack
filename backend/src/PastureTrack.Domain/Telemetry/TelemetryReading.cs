namespace PastureTrack.Domain;

/// <summary>What a collar reports, before anything has been checked.</summary>
public sealed record TelemetryReading(
    string? DeviceIdentifier, double Latitude, double Longitude, double BatteryPercent, DateTime RecordedAt)
{
    /// <summary>
    /// Set by a sender that worked the position out from who wore the collar. The reading is then
    /// refused unless that is also who wore it at <see cref="RecordedAt"/> (BR-004). A collar reports
    /// only what it measured, and leaves this unset.
    /// </summary>
    public PositionOwner? MadeFor { get; init; }
}

/// <param name="LivestockId">The animal wearing the collar, or null for none.</param>
public sealed record PositionOwner(long? LivestockId);

/// <summary>Why a reading was not accepted (AC-010.4).</summary>
public enum TelemetryRejection
{
    InvalidIdentifier,
    UnknownDevice,
    InvalidPosition,
    InvalidBattery,
    InvalidTime,
    FutureTime,

    /// <summary>The position was made for someone who was not wearing the collar at the recorded time.</summary>
    WearerChanged,
}

/// <summary>The checks a reading passes before it may be matched to a collar.</summary>
public static class TelemetryValidation
{
    /// <summary>
    /// Null when the reading is acceptable. A recorded time beyond the tolerance ahead of the server
    /// is refused (BR-008, "valid"): accepted, it would hold the current position until that time came.
    /// Comparisons are written so that a value that is not a number fails them.
    /// </summary>
    public static TelemetryRejection? Check(TelemetryReading reading, DateTime now, TimeSpan futureTolerance)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (reading.DeviceIdentifier?.Trim() is not { Length: > 0 and <= BusinessIdentifier.MaxLength })
        {
            return TelemetryRejection.InvalidIdentifier;
        }

        if (!(reading.Latitude is >= -90 and <= 90 && reading.Longitude is >= -180 and <= 180))
        {
            return TelemetryRejection.InvalidPosition;
        }

        if (!(reading.BatteryPercent is >= 0 and <= 100))
        {
            return TelemetryRejection.InvalidBattery;
        }

        if (reading.RecordedAt.Kind != DateTimeKind.Utc || reading.RecordedAt == default)
        {
            return TelemetryRejection.InvalidTime;
        }

        return reading.RecordedAt > now + futureTolerance ? TelemetryRejection.FutureTime : null;
    }
}
