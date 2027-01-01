using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Assignments;

/// <summary>
/// An assignment as sent. Times are not members, so whatever a caller sends for them is never read:
/// the server decides when a collar changes hands.
/// </summary>
/// <param name="LivestockId">The animal.</param>
/// <param name="DeviceId">The collar to put on it.</param>
/// <param name="ReplaceExisting">True to take off the collar it wears as part of the same operation.</param>
/// <param name="ExpectedAssignmentId">With a replacement only: the assignment the caller was shown.</param>
public sealed record AssignCollarRequest(
    long? LivestockId, long? DeviceId, bool? ReplaceExisting, long? ExpectedAssignmentId);

/// <summary>
/// Nothing, as a JSON object. Requiring it means that another web page cannot send the command
/// without a preflight request, which this server does not allow.
/// </summary>
public sealed record EndAssignmentRequest;

/// <summary>An assignment after a write.</summary>
/// <param name="Id">Key of the assignment.</param>
/// <param name="LivestockId">The animal.</param>
/// <param name="DeviceId">The collar.</param>
/// <param name="StartedAt">When the collar was put on.</param>
/// <param name="EndedAt">When it was taken off, or null while it is worn.</param>
/// <param name="Replaced">The assignment that a replacement ended, or null.</param>
public sealed record AssignmentResponse(
    long Id, long LivestockId, long DeviceId, DateTime StartedAt, DateTime? EndedAt, ReplacedAssignment? Replaced)
{
    internal static AssignmentResponse From(DeviceAssignment assignment, DeviceAssignment? replaced = null) =>
        new(
            assignment.Id,
            assignment.LivestockId,
            assignment.DeviceId,
            assignment.StartedAt,
            assignment.EndedAt,
            replaced is null ? null : new ReplacedAssignment(replaced.Id, replaced.DeviceId, replaced.EndedAt!.Value));
}

public sealed record ReplacedAssignment(long Id, long DeviceId, DateTime EndedAt);

/// <summary>A validated assignment.</summary>
/// <param name="LivestockId">The animal.</param>
/// <param name="DeviceId">The collar.</param>
/// <param name="ReplacedId">The assignment to end, or null when the animal should wear nothing.</param>
public sealed record NewAssignment(long LivestockId, long DeviceId, long? ReplacedId)
{
    public static NewAssignment? Parse(AssignCollarRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        if (request.LivestockId is not > 0)
        {
            errors["livestockId"] = ["Choose an animal."];
        }

        if (request.DeviceId is not > 0)
        {
            errors["deviceId"] = ["Choose a collar."];
        }

        if (request.ReplaceExisting == true && request.ExpectedAssignmentId is not > 0)
        {
            errors["expectedAssignmentId"] = ["Send the assignment you are replacing."];
        }
        else if (request.ReplaceExisting != true && request.ExpectedAssignmentId is not null)
        {
            errors["expectedAssignmentId"] = ["Send this only when replacing a collar."];
        }

        return errors.Count > 0
            ? null
            : new NewAssignment(request.LivestockId!.Value, request.DeviceId!.Value, request.ExpectedAssignmentId);
    }
}

public enum AssignmentOutcome
{
    Done,
    LivestockNotFound,
    DeviceNotFound,
    AssignmentNotFound,
    Archived,
    AnimalAssigned,
    DeviceAssigned,
    Changed,
    Ended,
    TimeConflict,
}

/// <summary>The animal that already has the collar.</summary>
public sealed record AssignmentWearer(long Id, string Identifier);

/// <param name="Outcome">What happened. Anything but Done means that nothing was written.</param>
/// <param name="Assignment">The assignment, when done.</param>
/// <param name="Wearer">Who has the collar, when that is why it was refused.</param>
public sealed record AssignmentResult(
    AssignmentOutcome Outcome, AssignmentResponse? Assignment = null, AssignmentWearer? Wearer = null);
