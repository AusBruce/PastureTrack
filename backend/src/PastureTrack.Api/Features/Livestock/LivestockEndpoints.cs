using Microsoft.AspNetCore.Http.HttpResults;

namespace PastureTrack.Api.Features.Livestock;

public static class LivestockEndpoints
{
    public static IServiceCollection AddLivestock(this IServiceCollection services) =>
        services.AddScoped<ListLivestockHandler>().AddScoped<GetLivestockHandler>();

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
                    : TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Animal not found"))
            .WithName("GetLivestock")
            .WithSummary("One animal with its current paddock and collar, last location and active alerts")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);
        return routes;
    }
}
