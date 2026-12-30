namespace PastureTrack.Domain;

/// <summary>Whether a collar is being heard from. Whether it is assigned is a separate fact.</summary>
public enum Connectivity
{
    Online,
    Offline,
    AwaitingFirstSignal,
}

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

    /// <summary>
    /// Whether the collar was offline at any time between <paramref name="since"/> and the last of the
    /// later receipts, which are in order of receipt.
    /// </summary>
    public static bool WentSilent(DateTime since, IEnumerable<DateTime> laterReceipts, int thresholdMinutes)
    {
        ArgumentNullException.ThrowIfNull(laterReceipts);
        foreach (var received in laterReceipts)
        {
            if (since < Cutoff(received, thresholdMinutes))
            {
                return true;
            }

            since = received;
        }

        return false;
    }

    /// <summary>
    /// BR-007, A7 and Q17. A collar that has never reported is awaiting its first signal unless it has
    /// been assigned for longer than the threshold, when it is offline.
    /// </summary>
    /// <param name="lastReceivedAt">When the server last heard from the collar, or null if never.</param>
    /// <param name="assignedAt">When the current assignment started, or null if unassigned.</param>
    /// <param name="cutoff">From <see cref="Cutoff"/>.</param>
    public static Connectivity StatusOf(DateTime? lastReceivedAt, DateTime? assignedAt, DateTime cutoff)
    {
        if (lastReceivedAt is { } received)
        {
            return received < cutoff ? Connectivity.Offline : Connectivity.Online;
        }

        return assignedAt < cutoff ? Connectivity.Offline : Connectivity.AwaitingFirstSignal;
    }
}
