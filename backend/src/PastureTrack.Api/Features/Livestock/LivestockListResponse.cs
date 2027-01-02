using System.Text.Json.Serialization;

namespace PastureTrack.Api.Features.Livestock;

/// <summary>One page of the animals that match, and how many match in all.</summary>
public sealed record LivestockListResponse(
    IReadOnlyList<LivestockListItem> Items, int Page, int PageSize, int TotalCount);

/// <param name="Id">Key of the animal.</param>
/// <param name="Identifier">The farm's identifier.</param>
/// <param name="Name">Null when the animal has none.</param>
/// <param name="Type">Cattle or Sheep.</param>
/// <param name="PaddockId">The current paddock, or null.</param>
/// <param name="PaddockName">The current paddock's name, or null.</param>
/// <param name="CollarIdentifier">The collar worn now, or null.</param>
/// <param name="CollarStatus">State of that collar (BR-007, A7).</param>
/// <param name="ActiveAlertCount">Unresolved alerts about the animal itself, not about its collar.</param>
/// <param name="PaddockAssignmentId">The current paddock assignment, or null. Sent back to move the animal.</param>
public sealed record LivestockListItem(
    long Id,
    string Identifier,
    string? Name,
    string Type,
    long? PaddockId,
    string? PaddockName,
    string? CollarIdentifier,
    CollarStatus CollarStatus,
    int ActiveAlertCount,
    long? PaddockAssignmentId);

[JsonConverter(typeof(JsonStringEnumConverter<CollarStatus>))]
public enum CollarStatus
{
    Unassigned,
    Online,
    Offline,
    AwaitingFirstSignal,
}
