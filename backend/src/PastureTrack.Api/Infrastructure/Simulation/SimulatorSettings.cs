namespace PastureTrack.Api.Infrastructure.Simulation;

/// <summary>From the <c>Simulator</c> configuration section (proposed, Q9).</summary>
public sealed class SimulatorSettings
{
    public const string Section = "Simulator";
    public const int MinIntervalSeconds = 5;
    public const int MaxIntervalSeconds = 600;

    /// <summary>The interval used when a start does not name one.</summary>
    public int IntervalSeconds { get; set; } = 30;

    /// <summary>
    /// Starts reporting when the server starts. For a read-only demonstration, which nobody can
    /// start by request; off otherwise.
    /// </summary>
    public bool AutoStart { get; set; }

    /// <summary>
    /// The most readings to hold, so that an unattended run cannot fill the disk. Once that many are
    /// stored the simulator stops; with telemetry retention on, it instead waits for old readings to
    /// be removed and carries on. Unset or 0, there is no limit.
    /// </summary>
    public long MaxStoredReadings { get; set; }

    /// <summary>Fixes the random choices, for repeatable runs. Unset, each run differs.</summary>
    public int? Seed { get; set; }
}
