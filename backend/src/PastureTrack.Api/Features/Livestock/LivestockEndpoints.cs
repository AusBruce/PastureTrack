using Microsoft.AspNetCore.Http.HttpResults;
using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Features.Livestock;

public static class LivestockEndpoints
{
    public static IServiceCollection AddLivestock(this IServiceCollection services) =>
        services.AddScoped<ListLivestockHandler>()
            .AddScoped<GetLivestockHandler>()
            .AddScoped<RegisterLivestockHandler>()
            .AddScoped<UpdateLivestockHandler>()
            .AddScoped<ArchiveLivestockHandler>();

    public static IEndpointRouteBuilder MapLivestock(this IEndpointRouteBuilder routes)
    {
        var livestock = routes.MapGroup("/api/v1/livestock").WithTags("Livestock");

        livestock.MapGet("/", async Task<Results<Ok<LivestockListResponse>, ValidationProblem>> (
                [AsParameters] LivestockQueryParameters parameters,
                ListLivestockHandler handler,
                CancellationToken cancellationToken) =>
            {
                var query = LivestockQuery.Parse(parameters, out var errors);
                return query is null
                    ? TypedResults.ValidationProblem(errors)
                    : TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
            })
            .WithName("ListLivestock")
            .WithSummary("Search, filter, sort and page the animals that are not archived")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // A key that is not a number does not match, and is an unknown address like any other (404).
        livestock.MapGet("/{id:long}", async Task<Results<Ok<LivestockDetailResponse>, ProblemHttpResult>> (
                long id, GetLivestockHandler handler, CancellationToken cancellationToken) =>
                await handler.HandleAsync(id, cancellationToken) is { } animal
                    ? TypedResults.Ok(animal)
                    : NotFound())
            .WithName("GetLivestock")
            .WithSummary("One animal with its current paddock and collar, last location and active alerts")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // Elsewhere the routes do not exist, so a write is a 405 and reaches no code (PT-035 will guard).
        if (WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>()))
        {
            MapWrites(livestock);
            MapArchive(livestock);
        }

        return routes;
    }

    private static void MapWrites(RouteGroupBuilder livestock)
    {
        livestock.MapPost("/", async Task<Results<Created<LivestockRecordResponse>, ValidationProblem, ProblemHttpResult>> (
                RegisterLivestockRequest request,
                RegisterLivestockHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (NewLivestock.Parse(request, out var errors) is not { } valid)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var (outcome, animal) = await handler.HandleAsync(valid, cancellationToken);
                return outcome switch
                {
                    RegisterOutcome.Registered =>
                        TypedResults.Created($"/api/v1/livestock/{animal!.Id}", animal),
                    RegisterOutcome.DuplicateIdentifier => DuplicateIdentifier(),
                    _ => Conflict(ProblemTypes.FarmMissing, "There is no farm to register animals on"),
                };
            })
            .WithName("RegisterLivestock")
            .WithSummary("Register an animal")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        livestock.MapPut("/{id:long}", async Task<Results<Ok<LivestockRecordResponse>, ValidationProblem, ProblemHttpResult>> (
                long id,
                UpdateLivestockRequest request,
                UpdateLivestockHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (LivestockChange.Parse(request, out var errors) is not { } change)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var (outcome, animal) = await handler.HandleAsync(id, change, cancellationToken);
                return outcome switch
                {
                    UpdateOutcome.Updated => TypedResults.Ok(animal),
                    UpdateOutcome.NotFound => NotFound(),
                    UpdateOutcome.Archived =>
                        Conflict(ProblemTypes.LivestockArchived, "An archived animal cannot be edited"),
                    _ => Conflict(ProblemTypes.VersionConflict, "The animal was changed by someone else"),
                };
            })
            .WithName("UpdateLivestock")
            .WithSummary("Change the name and type of an animal")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>A JSON body is required, so another web page cannot send this without a preflight.</summary>
    private static void MapArchive(RouteGroupBuilder livestock) =>
        livestock.MapPost("/{id:long}/archive", async Task<Results<Ok<ArchivedLivestockResponse>, ValidationProblem, ProblemHttpResult>> (
                long id,
                ArchiveLivestockRequest request,
                ArchiveLivestockHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (request.Version is not >= 0)
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["version"] = ["Send the version you read."],
                    });
                }

                var (outcome, animal) = await handler.HandleAsync(id, request, cancellationToken);
                return outcome switch
                {
                    ArchiveOutcome.Archived => TypedResults.Ok(animal),
                    ArchiveOutcome.NotFound => NotFound(),
                    ArchiveOutcome.VersionConflict =>
                        Conflict(ProblemTypes.VersionConflict, "The animal was changed by someone else"),
                    ArchiveOutcome.AssignmentChanged => Conflict(
                        ProblemTypes.AssignmentChanged, "The animal's collar or paddock was changed by someone else"),
                    _ => Conflict(
                        ProblemTypes.AssignmentTimeConflict,
                        "The assignment history is ahead of the server's clock. Try again shortly"),
                };
            })
            .WithName("ArchiveLivestock")
            .WithSummary("Retire an animal, ending its assignments and resolving its own alerts")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

    private static ProblemHttpResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Animal not found");

    private static ProblemHttpResult Conflict(string type, string title) =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, type: type, title: title);

    private static ProblemHttpResult DuplicateIdentifier()
    {
        const string message = "This animal ID is already in use. Archived animals keep their IDs.";
        return TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: ProblemTypes.DuplicateIdentifier,
            title: "Animal ID already in use",
            extensions: new Dictionary<string, object?>
            {
                ["errors"] = new Dictionary<string, string[]> { ["identifier"] = [message] },
            });
    }
}
