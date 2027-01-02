namespace PastureTrack.Api.Infrastructure.Monitoring;

/// <summary>
/// Demonstration settings, proposed for open questions Q3 and Q9 and awaiting business confirmation.
/// Read from the <c>Monitoring</c> configuration section.
/// </summary>
public sealed class MonitoringSettings
{
    public const string Section = "Monitoring";

    /// <summary>Q3: how old a position may be, by its recorded time, and still be current.</summary>
    public int LocationFreshnessMinutes { get; set; } = 5;

    /// <summary>Q3: a longer silence than this starts a new segment of movement history.</summary>
    public int HistoryGapMinutes { get; set; } = 10;

    /// <summary>Q9: how often an open map asks for positions again.</summary>
    public int MapRefreshSeconds { get; set; } = 10;

    /// <summary>
    /// How far ahead of the server a collar's clock may be. BR-008 calls a later recorded time invalid
    /// beyond "a small clock tolerance" without giving it; this is the proposed value.
    /// </summary>
    public int FutureToleranceSeconds { get; set; } = 60;

    /// <summary>How often every collar is checked for silence and low battery.</summary>
    public int OfflineCheckSeconds { get; set; } = 30;

    /// <summary>How often an open page reads again, connected or not, to recover a missed notice.</summary>
    public int ReconcileSeconds { get; set; } = 30;

    public TimeSpan LocationFreshness => TimeSpan.FromMinutes(LocationFreshnessMinutes);

    public TimeSpan HistoryGap => TimeSpan.FromMinutes(HistoryGapMinutes);

    public TimeSpan FutureTolerance => TimeSpan.FromSeconds(FutureToleranceSeconds);

    internal bool IsValid() =>
        LocationFreshnessMinutes is >= 1 and <= 1440
        && HistoryGapMinutes is >= 1 and <= 1440
        && MapRefreshSeconds is >= 5 and <= 300
        && FutureToleranceSeconds is >= 0 and <= 300
        && OfflineCheckSeconds is >= 5 and <= 300
        && ReconcileSeconds is >= 10 and <= 600;
}

public static class MonitoringExtensions
{
    public static IServiceCollection AddMonitoringSettings(this IServiceCollection services)
    {
        services.AddOptions<MonitoringSettings>()
            .BindConfiguration(MonitoringSettings.Section)
            .Validate(
                settings => settings.IsValid(),
                "Monitoring settings are out of range: freshness and gap 1 to 1440 minutes, "
                + "map refresh and offline check 5 to 300 seconds, reconciliation 10 to 600 seconds, "
                + "clock tolerance 0 to 300 seconds.")
            .ValidateOnStart();
        return services;
    }
}
