using Microsoft.AspNetCore.Http.HttpResults;

namespace PastureTrack.Api.Features.Livestock;

public static class LivestockEndpoints
{
    public static IServiceCollection AddLivestock(this IServiceCollection services) =>
        services.AddScoped<ListLivestockHandler>();

    public static IEndpointRouteBuilder MapLivestock(this IEndpointRouteBuilder routes)
    {
        routes.MapGroup("/api/v1/livestock")
            .WithTags("Livestock")
            .MapGet("/", async Task<Results<Ok<LivestockListResponse>, ValidationProblem>> (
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
        return routes;
    }
}
