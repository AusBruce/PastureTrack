using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Paddocks;

/// <summary>Animals to be put in one paddock, as sent.</summary>
/// <param name="PaddockId">Where they are to go.</param>
/// <param name="Animals">Who is to move, each with what the caller was shown.</param>
public sealed record AssignPaddockRequest(long? PaddockId, IReadOnlyList<PaddockMoveRequest?>? Animals);

/// <param name="LivestockId">The animal.</param>
/// <param name="ExpectedAssignmentId">Its paddock assignment as the caller was shown it; null for none.</param>
public sealed record PaddockMoveRequest(long? LivestockId, long? ExpectedAssignmentId);

/// <summary>Assignments to end together, as sent.</summary>
public sealed record EndPaddockAssignmentsRequest(IReadOnlyList<long>? AssignmentIds);

public sealed record PaddockMove(long LivestockId, long? ExpectedAssignmentId);

public sealed record PaddockMoves(long PaddockId, IReadOnlyList<PaddockMove> Animals)
{
    /// <summary>More than one farm's herd is not moved in one request.</summary>
    public const int MaxAnimals = 500;

    public static PaddockMoves? Parse(AssignPaddockRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        if (request.PaddockId is not > 0)
        {
            errors["paddockId"] = ["Choose a paddock."];
        }

        var sent = request.Animals ?? [];
        if (sent.Count is 0 or > MaxAnimals)
        {
            errors["animals"] = [$"Choose from 1 to {MaxAnimals} animals."];
        }
        else if (sent.Any(a => a?.LivestockId is not > 0))
        {
            errors["animals"] = ["Every entry needs an animal."];
        }
        else if (sent.Select(a => a!.LivestockId).Distinct().Count() < sent.Count)
        {
            errors["animals"] = ["Name each animal once."];
        }

        return errors.Count > 0
            ? null
            : new PaddockMoves(
                request.PaddockId!.Value,
                [.. sent.Select(a => new PaddockMove(a!.LivestockId!.Value, a.ExpectedAssignmentId))]);
    }

    public static IReadOnlyList<long>? ParseEnding(
        EndPaddockAssignmentsRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        var ids = request.AssignmentIds ?? [];
        if (ids.Count is 0 or > MaxAnimals)
        {
            errors["assignmentIds"] = [$"Choose from 1 to {MaxAnimals} assignments."];
        }
        else if (ids.Distinct().Count() < ids.Count)
        {
            errors["assignmentIds"] = ["Name each assignment once."];
        }

        return errors.Count > 0 ? null : ids;
    }
}

public sealed record PaddockAssignmentResponse(
    long Id, long LivestockId, long PaddockId, DateTime StartedAt, DateTime? EndedAt)
{
    internal static PaddockAssignmentResponse From(PaddockAssignment a) =>
        new(a.Id, a.LivestockId, a.PaddockId, a.StartedAt, a.EndedAt);
}

/// <param name="Assigned">The assignments that were started.</param>
/// <param name="Unchanged">Animals that were already in the paddock, for which nothing was written.</param>
public sealed record PaddockAssigned(
    IReadOnlyList<PaddockAssignmentResponse> Assigned, IReadOnlyList<long> Unchanged);

/// <summary>The assignments that were ended.</summary>
public sealed record PaddockAssignmentsEnded(IReadOnlyList<PaddockAssignmentResponse> Ended);

/// <summary>Why one entry stopped a whole request.</summary>
/// <param name="LivestockId">The animal, where known.</param>
/// <param name="AssignmentId">The assignment, for a request to end some.</param>
/// <param name="Reason">NotFound, Archived, Changed or Ended.</param>
public sealed record PaddockRefusal(long? LivestockId, long? AssignmentId, string Reason);
