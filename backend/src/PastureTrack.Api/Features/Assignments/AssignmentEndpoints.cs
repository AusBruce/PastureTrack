using Microsoft.AspNetCore.Http.HttpResults;
using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Features.Assignments;

public static class AssignmentEndpoints
{
    public static IServiceCollection AddAssignments(this IServiceCollection services) =>
        services.AddScoped<AssignCollarHandler>()
            .AddScoped<EndAssignmentHandler>()
            .AddScoped<GetAssignmentHistoryHandler>();

    public static IEndpointRouteBuilder MapAssignments(this IEndpointRouteBuilder routes)
    {
        var assignments = routes.MapGroup("/api/v1/device-assignments").WithTags("Device assignments");

        assignments.MapGet("/", async Task<Results<Ok<AssignmentHistoryResponse>, ValidationProblem, ProblemHttpResult>> (
                [AsParameters] AssignmentHistoryParameters parameters,
                GetAssignmentHistoryHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (AssignmentHistoryQuery.Parse(parameters, out var errors) is not { } query)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                if (await handler.HandleAsync(query, cancellationToken) is { } history)
                {
                    return TypedResults.Ok(history);
                }

                return Refused(new AssignmentResult(query.LivestockId is null
                    ? AssignmentOutcome.DeviceNotFound
                    : AssignmentOutcome.LivestockNotFound));
            })
            .WithName("ListAssignmentHistory")
            .WithSummary("The collar assignments of one animal or of one collar, newest first")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // Elsewhere the writes do not exist: a POST here is then a 405, and on /{id}/end a 404.
        if (!WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>()))
        {
            return routes;
        }

        assignments.MapPost("/", async Task<Results<Created<AssignmentResponse>, ValidationProblem, ProblemHttpResult>> (
                AssignCollarRequest request,
                AssignCollarHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (NewAssignment.Parse(request, out var errors) is not { } valid)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var result = await handler.HandleAsync(valid, cancellationToken);
                // No Location: an assignment has no address of its own to read it from.
                return result.Outcome == AssignmentOutcome.Done
                    ? TypedResults.Created((string?)null, result.Assignment)
                    : Refused(result);
            })
            .WithName("AssignCollar")
            .WithSummary("Put a collar on an animal, optionally in place of the one it wears")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        assignments.MapPost("/{id:long}/end", async Task<Results<Ok<AssignmentResponse>, ProblemHttpResult>> (
                long id,
                EndAssignmentRequest request,
                EndAssignmentHandler handler,
                CancellationToken cancellationToken) =>
            {
                var result = await handler.HandleAsync(id, cancellationToken);
                return result.Outcome == AssignmentOutcome.Done
                    ? TypedResults.Ok(result.Assignment)
                    : Refused(result);
            })
            .WithName("EndAssignment")
            .WithSummary("Take a collar off, keeping the assignment in history")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return routes;
    }

    private static ProblemHttpResult Refused(AssignmentResult result)
    {
        var (status, type, title) = result.Outcome switch
        {
            AssignmentOutcome.LivestockNotFound => (404, ProblemTypes.LivestockNotFound, "Animal not found"),
            AssignmentOutcome.DeviceNotFound => (404, ProblemTypes.DeviceNotFound, "Device not found"),
            AssignmentOutcome.AssignmentNotFound => (404, ProblemTypes.AssignmentNotFound, "Assignment not found"),
            AssignmentOutcome.Archived =>
                (409, ProblemTypes.LivestockArchived, "An archived animal cannot be given a collar"),
            AssignmentOutcome.AnimalAssigned =>
                (409, ProblemTypes.AnimalAlreadyAssigned, "The animal already has a collar"),
            AssignmentOutcome.DeviceAssigned =>
                (409, ProblemTypes.DeviceAlreadyAssigned, "The collar is already on an animal"),
            AssignmentOutcome.Changed =>
                (409, ProblemTypes.AssignmentChanged, "The animal's collar was changed by someone else"),
            AssignmentOutcome.Ended => (409, ProblemTypes.AssignmentEnded, "The assignment has already ended"),
            AssignmentOutcome.TimeConflict => (409, ProblemTypes.AssignmentTimeConflict,
                "The assignment history is ahead of the server's clock. Try again shortly"),
            _ => throw new InvalidOperationException($"{result.Outcome} is not a refusal."),
        };

        return TypedResults.Problem(
            statusCode: status,
            type: type,
            title: title,
            extensions: result.Wearer is { } wearer
                ? new Dictionary<string, object?> { ["wearer"] = wearer }
                : null);
    }
}
