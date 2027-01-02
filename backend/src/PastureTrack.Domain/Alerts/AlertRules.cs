namespace PastureTrack.Domain;

/// <summary>What an evaluation does to the one alert a subject may have active for a condition.</summary>
public enum AlertChange
{
    None,
    Raise,
    Resolve,
}

public static class AlertRules
{
    /// <summary>
    /// BR-010: a condition that goes on keeps its one alert. Where there is no usable evidence, nothing
    /// is raised and nothing is resolved.
    /// </summary>
    /// <param name="abnormal">Whether the condition holds now, or null if that cannot be judged.</param>
    /// <param name="active">Whether the subject already has an unresolved alert for it.</param>
    public static AlertChange Next(bool? abnormal, bool active) => abnormal switch
    {
        true when !active => AlertChange.Raise,
        false when active => AlertChange.Resolve,
        _ => AlertChange.None,
    };

    /// <summary>
    /// BR-008: whether an animal is outside the paddock expected of it. Without an assignment there is
    /// nothing to breach. Without an eligible current position, or a boundary that can be read, there
    /// is no evidence either way.
    /// </summary>
    /// <param name="assigned">Whether the animal has a paddock.</param>
    /// <param name="fence">That paddock's boundary, or null if it cannot be read.</param>
    /// <param name="current">A position that says where the animal is now, or null.</param>
    public static bool? Breaching(bool assigned, PaddockFence? fence, GeoCoordinate? current)
    {
        if (!assigned)
        {
            return false;
        }

        return fence is null || current is not { } position ? null : !fence.Contains(position);
    }
}
