namespace PastureTrack.Domain;

/// <summary>The single farm, with its timezone and alert thresholds.</summary>
public sealed class Farm
{
    public const int NameMaxLength = 100;
    public const int DefaultLowBatteryPercent = 20;
    public const int DefaultOfflineMinutes = 15;

    // Proposed ranges (AC-017.2).
    public const int MinLowBatteryPercent = 1;
    public const int MaxLowBatteryPercent = 99;
    public const int MinOfflineMinutes = 1;
    public const int MaxOfflineMinutes = 1440;

    private Farm()
    {
    }

    public Farm(string name, string timeZoneId, string dataSetId)
    {
        Name = Text.Required(name, nameof(name), NameMaxLength);
        TimeZoneId = Text.Required(timeZoneId, nameof(timeZoneId), NameMaxLength);
        DataSetId = Text.Required(dataSetId, nameof(dataSetId), NameMaxLength);
    }

    public long Id { get; private set; }

    public string Name { get; private set; } = "";

    public string TimeZoneId { get; private set; } = "";

    public int LowBatteryPercent { get; private set; } = DefaultLowBatteryPercent;

    public int OfflineMinutes { get; private set; } = DefaultOfflineMinutes;

    /// <summary>Orders changes to live state.</summary>
    public long LiveRevision { get; private set; }

    /// <summary>Changes when the data is replaced, so that clients discard what they hold.</summary>
    public string DataSetId { get; private set; } = "";

    public int Version { get; private set; }

    public long NextLiveRevision() => ++LiveRevision;

    /// <summary>
    /// Sets when a battery is low and when a silent collar is offline (FR-017). The version counts
    /// these edits only, and moves only when something is different.
    /// </summary>
    public bool ChangeThresholds(int lowBatteryPercent, int offlineMinutes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(lowBatteryPercent, MinLowBatteryPercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lowBatteryPercent, MaxLowBatteryPercent);
        ArgumentOutOfRangeException.ThrowIfLessThan(offlineMinutes, MinOfflineMinutes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offlineMinutes, MaxOfflineMinutes);

        if (lowBatteryPercent == LowBatteryPercent && offlineMinutes == OfflineMinutes)
        {
            return false;
        }

        LowBatteryPercent = lowBatteryPercent;
        OfflineMinutes = offlineMinutes;
        Version++;
        return true;
    }
}
