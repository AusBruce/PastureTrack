namespace PastureTrack.Domain;

/// <summary>Whether a stored position may be shown as where something is now (BR-013).</summary>
public static class LocationPolicy
{
    /// <summary>
    /// Judged by when the collar recorded the position, never by when the server received it, so that a
    /// delayed upload does not look current. Exactly the threshold is still current, as for BR-007.
    /// </summary>
    public static bool IsCurrent(DateTime recordedAt, DateTime now, TimeSpan freshness) =>
        recordedAt >= now - freshness;

    /// <summary>
    /// An animal's position is current only if it carries no stale mark, the collar it wears now is
    /// being heard from, that assignment had started when the position was recorded, and it is recent.
    /// </summary>
    /// <param name="markedStale">The stored mark: the collar changed, or the position was already old.</param>
    /// <param name="status">The worn collar's connectivity, or null when the animal wears none.</param>
    /// <param name="recordedAt">When the collar recorded the position.</param>
    /// <param name="assignedAt">When the current assignment started, or null.</param>
    /// <param name="now">The instant everything is judged at.</param>
    /// <param name="freshness">How old a current position may be.</param>
    public static bool IsStale(
        bool markedStale, Connectivity? status, DateTime recordedAt, DateTime? assignedAt, DateTime now,
        TimeSpan freshness) =>
        markedStale
        || status != Connectivity.Online
        || assignedAt is null
        || recordedAt < assignedAt
        || !IsCurrent(recordedAt, now, freshness);
}
