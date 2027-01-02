namespace PastureTrack.Api.Features.Telemetry;

/// <summary>From the <c>Telemetry</c> configuration section.</summary>
public sealed class TelemetrySettings
{
    public const string Section = "Telemetry";

    /// <summary>
    /// How many hours of readings are kept. Unset or 0, every reading is kept (Q6); a disposable
    /// demonstration database asks for a limit so that it can run unattended.
    /// </summary>
    public int RetentionHours { get; set; }

    /// <summary>How often expired readings are looked for, after once at start.</summary>
    public int CleanupIntervalMinutes { get; set; } = 10;

    /// <summary>The most readings one transaction removes, which bounds how long it holds the write lock.</summary>
    public int CleanupBatchSize { get; set; } = 2000;

    public bool RetentionEnabled => RetentionHours > 0;

    internal bool IsValid() =>
        RetentionHours is >= 0 and <= 8760
        && CleanupIntervalMinutes is >= 1 and <= 1440
        && CleanupBatchSize is >= 1 and <= 10000;
}
