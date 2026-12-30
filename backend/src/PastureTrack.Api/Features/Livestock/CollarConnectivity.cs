namespace PastureTrack.Api.Features.Livestock;

/// <summary>State of the collar an animal wears, shared by the list and the detail view.</summary>
internal static class CollarConnectivity
{
    /// <summary>
    /// BR-007 and A7. <paramref name="cutoff"/> comes from <see cref="Domain.ConnectivityPolicy.Cutoff"/>.
    /// The list's status filter states the same rules in SQL.
    /// </summary>
    public static CollarStatus StatusOf(bool worn, DateTime? lastReceivedAt, DateTime? assignedAt, DateTime cutoff)
    {
        if (!worn)
        {
            return CollarStatus.Unassigned;
        }

        if (lastReceivedAt is { } received)
        {
            return received < cutoff ? CollarStatus.Offline : CollarStatus.Online;
        }

        return assignedAt < cutoff ? CollarStatus.Offline : CollarStatus.AwaitingFirstSignal;
    }
}
