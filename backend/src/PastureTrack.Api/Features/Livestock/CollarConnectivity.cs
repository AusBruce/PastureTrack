using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Livestock;

/// <summary>State of the collar an animal wears, shared by the list and the detail view.</summary>
internal static class CollarConnectivity
{
    /// <summary>
    /// <see cref="ConnectivityPolicy.StatusOf"/>, or unassigned when the animal wears no collar.
    /// The list's status filter states the same rules in SQL.
    /// </summary>
    public static CollarStatus StatusOf(bool worn, DateTime? lastReceivedAt, DateTime? assignedAt, DateTime cutoff) =>
        !worn
            ? CollarStatus.Unassigned
            : ConnectivityPolicy.StatusOf(lastReceivedAt, assignedAt, cutoff) switch
            {
                Connectivity.Online => CollarStatus.Online,
                Connectivity.Offline => CollarStatus.Offline,
                _ => CollarStatus.AwaitingFirstSignal,
            };
}
