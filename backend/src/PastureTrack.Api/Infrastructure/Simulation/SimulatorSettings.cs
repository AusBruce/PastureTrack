namespace PastureTrack.Api.Infrastructure.Simulation;

/// <summary>From the <c>Simulator</c> configuration section (proposed, Q9).</summary>
public sealed class SimulatorSettings
{
    public const string Section = "Simulator";
    public const int MinIntervalSeconds = 5;
    public const int MaxIntervalSeconds = 600;

    /// <summary>The interval used when a start does not name one.</summary>
    public int IntervalSeconds { get; set; } = 30;

    /// <summary>Fixes the random choices, for repeatable runs. Unset, each run differs.</summary>
    public int? Seed { get; set; }
}
