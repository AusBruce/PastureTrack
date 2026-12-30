namespace PastureTrack.Domain;

public static class BatteryPolicy
{
    /// <summary>BR-006: low is below the threshold; the threshold itself is not low.</summary>
    public static bool IsLow(double batteryPercent, int thresholdPercent) => batteryPercent < thresholdPercent;
}

public static class ConnectivityPolicy
{
    /// <summary>BR-007: offline after more than the threshold; exactly the threshold is online.</summary>
    public static bool IsOffline(DateTime lastReceivedAt, DateTime now, int thresholdMinutes) =>
        lastReceivedAt < Cutoff(now, thresholdMinutes);

    /// <summary>The earliest receipt time that still counts as online, for use in queries.</summary>
    public static DateTime Cutoff(DateTime now, int thresholdMinutes) => now.AddMinutes(-thresholdMinutes);
}
