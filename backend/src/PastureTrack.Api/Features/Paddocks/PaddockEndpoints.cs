using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Paddocks;

public static class PaddockEndpoints
{
    public static IServiceCollection AddPaddocks(this IServiceCollection services) =>
        services.AddScoped<PaddockWrites>().AddScoped<PaddockAssignmentWrites>();

    public static IEndpointRouteBuilder MapPaddocks(this IEndpointRouteBuilder routes)
    {
        var paddocks = routes.MapGroup("/api/v1/paddocks").WithTags("Paddocks");

        paddocks.MapGet("/", async Task<Ok<List<PaddockOption>>> (
                PastureTrackDbContext context, CancellationToken cancellationToken) =>
            {
                var assigned = context.CurrentPaddockAssignments();
                return TypedResults.Ok(await context.Paddocks
                    .Where(p => p.RetiredAt == null)
                    .OrderBy(p => p.Name)
                    .Select(p => new PaddockOption(p.Id, p.Name, assigned.Count(a => a.PaddockId == p.Id)))
                    .ToListAsync(cancellationToken));
            })
            .WithName("ListPaddocks")
            .WithSummary("The paddocks in use, with how many animals each has")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        paddocks.MapGet("/{id:long}", async Task<Results<Ok<PaddockDetail>, ProblemHttpResult>> (
                long id, PastureTrackDbContext context, CancellationToken cancellationToken) =>
            {
                await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);
                var paddock = await context.Paddocks.AsNoTracking()
                    .SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
                return paddock is null
                    ? Refused(new PaddockResult(PaddockOutcome.NotFound))
                    : TypedResults.Ok(PaddockDetail.From(
                        paddock, await context.AssignedToAsync(id, cancellationToken)));
            })
            .WithName("GetPaddock")
            .WithSummary("One paddock, retired or not, with its boundary and version")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // Elsewhere the writes do not exist.
        if (!WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>()))
        {
            return routes;
        }

        paddocks.MapPost("/", async Task<Results<Created<PaddockDetail>, ValidationProblem, ProblemHttpResult>> (
                SavePaddockRequest request, PaddockWrites writes, CancellationToken cancellationToken) =>
            {
                if (PaddockValues.Parse(request, out var errors) is not { } values)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var result = await writes.CreateAsync(values, cancellationToken);
                return result.Outcome == PaddockOutcome.Done
                    ? TypedResults.Created($"/api/v1/paddocks/{result.Paddock!.Id}", result.Paddock)
                    : Refused(result);
            })
            .WithName("CreatePaddock")
            .WithSummary("Add a paddock")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        paddocks.MapPut("/{id:long}", async Task<Results<Ok<PaddockDetail>, ValidationProblem, ProblemHttpResult>> (
                long id, SavePaddockRequest request, PaddockWrites writes, CancellationToken cancellationToken) =>
            {
                var values = PaddockValues.Parse(request, out var errors);
                if (request.Version is not >= 0)
                {
                    errors["version"] = ["Send the version of the record you are changing."];
                }

                if (values is null || errors.Count > 0)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var result = await writes.ChangeAsync(id, values, request.Version!.Value, cancellationToken);
                return result.Outcome == PaddockOutcome.Done
                    ? TypedResults.Ok(result.Paddock)
                    : Refused(result);
            })
            .WithName("UpdatePaddock")
            .WithSummary("Change a paddock's name and boundary")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        paddocks.MapDelete("/{id:long}", async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> (
                long id, int? version, PaddockWrites writes, CancellationToken cancellationToken) =>
            {
                if (version is not >= 0)
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["version"] = ["Send the version of the record you are retiring."],
                    });
                }

                var result = await writes.RetireAsync(id, version.Value, cancellationToken);
                return result.Outcome == PaddockOutcome.Done ? TypedResults.NoContent() : Refused(result);
            })
            .WithName("RetirePaddock")
            .WithSummary("Take an empty paddock out of use, keeping its history")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        routes.MapPaddockAssignmentWrites();
        return routes;
    }

    private static void MapPaddockAssignmentWrites(this IEndpointRouteBuilder routes)
    {
        var assignments = routes.MapGroup("/api/v1/paddock-assignments").WithTags("Paddock assignments");

        assignments.MapPost("/", async Task<Results<Ok<PaddockAssigned>, ValidationProblem, ProblemHttpResult>> (
                AssignPaddockRequest request,
                PaddockAssignmentWrites writes,
                CancellationToken cancellationToken) =>
            {
                if (PaddockMoves.Parse(request, out var errors) is not { } moves)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var result = await writes.AssignAsync(moves, cancellationToken);
                return result.Outcome == PaddockAssignmentOutcome.Done
                    ? TypedResults.Ok(result.Assigned)
                    : Refused(result);
            })
            .WithName("AssignPaddock")
            .WithSummary("Put one or more animals in a paddock, all of them or none")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        assignments.MapPost("/end", async Task<Results<Ok<PaddockAssignmentsEnded>, ValidationProblem, ProblemHttpResult>> (
                EndPaddockAssignmentsRequest request,
                PaddockAssignmentWrites writes,
                CancellationToken cancellationToken) =>
            {
                if (PaddockMoves.ParseEnding(request, out var errors) is not { } ids)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var result = await writes.EndAsync(ids, cancellationToken);
                return result.Outcome == PaddockAssignmentOutcome.Done
                    ? TypedResults.Ok(result.Ended)
                    : Refused(result);
            })
            .WithName("EndPaddockAssignments")
            .WithSummary("Take one or more animals out of their paddocks, all of them or none")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        assignments.MapPost("/{id:long}/end", async Task<Results<Ok<PaddockAssignmentResponse>, ProblemHttpResult>> (
                long id, PaddockAssignmentWrites writes, CancellationToken cancellationToken) =>
            {
                var result = await writes.EndAsync([id], cancellationToken);
                return result switch
                {
                    { Outcome: PaddockAssignmentOutcome.Done } => TypedResults.Ok(result.Ended!.Ended[0]),
                    { Refusals: [{ Reason: "NotFound" }] } => TypedResults.Problem(
                        statusCode: 404, type: ProblemTypes.AssignmentNotFound, title: "Assignment not found"),
                    { Refusals: [{ Reason: "Ended" }] } => TypedResults.Problem(
                        statusCode: 409, type: ProblemTypes.AssignmentEnded,
                        title: "The assignment has already ended"),
                    _ => Refused(result),
                };
            })
            .WithName("EndPaddockAssignment")
            .WithSummary("Take one animal out of its paddock, keeping the assignment in history")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static ProblemHttpResult Refused(PaddockResult result)
    {
        var (status, type, title) = result.Outcome switch
        {
            PaddockOutcome.NotFound => (404, ProblemTypes.PaddockNotFound, "Paddock not found"),
            PaddockOutcome.Retired => (409, ProblemTypes.PaddockRetired, "The paddock has been retired"),
            PaddockOutcome.VersionConflict =>
                (409, ProblemTypes.VersionConflict, "The paddock was changed by someone else"),
            PaddockOutcome.DuplicateName =>
                (409, ProblemTypes.DuplicateName, "Another paddock has this name"),
            PaddockOutcome.Occupied =>
                (409, ProblemTypes.PaddockOccupied, "Animals are still assigned to the paddock"),
            PaddockOutcome.FarmMissing => (409, ProblemTypes.FarmMissing, "There is no farm"),
            _ => throw new InvalidOperationException($"{result.Outcome} is not a refusal."),
        };

        return TypedResults.Problem(
            statusCode: status,
            type: type,
            title: title,
            extensions: result.Outcome switch
            {
                // BR-011 and AC-008.4: how many have to be moved first.
                PaddockOutcome.Occupied => new Dictionary<string, object?>
                {
                    ["assignedAnimals"] = result.AssignedAnimals,
                },
                PaddockOutcome.DuplicateName => new Dictionary<string, object?>
                {
                    ["errors"] = new Dictionary<string, string[]>
                    {
                        ["name"] = ["Another paddock has this name. Names of retired paddocks stay reserved."],
                    },
                },
                _ => null,
            });
    }

    private static ProblemHttpResult Refused(PaddockAssignmentResult result)
    {
        var (status, type, title) = result.Outcome switch
        {
            PaddockAssignmentOutcome.PaddockNotFound => (404, ProblemTypes.PaddockNotFound, "Paddock not found"),
            PaddockAssignmentOutcome.PaddockRetired =>
                (409, ProblemTypes.PaddockRetired, "The paddock has been retired"),
            PaddockAssignmentOutcome.Refused =>
                (409, ProblemTypes.PaddockAssignmentsRefused, "Nothing was changed"),
            PaddockAssignmentOutcome.TimeConflict => (409, ProblemTypes.AssignmentTimeConflict,
                "The assignment history is ahead of the server's clock. Try again shortly"),
            _ => throw new InvalidOperationException($"{result.Outcome} is not a refusal."),
        };

        return TypedResults.Problem(
            statusCode: status,
            type: type,
            title: title,
            extensions: result.Refusals is { } refused
                ? new Dictionary<string, object?> { ["animals"] = refused }
                : null);
    }
}
