using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Paddocks;

/// <summary>A paddock as a choice in a filter. Paddock management will add to this.</summary>
public sealed record PaddockOption(long Id, string Name);

public static class PaddockEndpoints
{
    public static IEndpointRouteBuilder MapPaddocks(this IEndpointRouteBuilder routes)
    {
        routes.MapGroup("/api/v1/paddocks")
            .WithTags("Paddocks")
            .MapGet("/", async Task<Ok<List<PaddockOption>>> (
                PastureTrackDbContext context, CancellationToken cancellationToken) =>
                TypedResults.Ok(await context.Paddocks.OrderBy(p => p.Name)
                    .Select(p => new PaddockOption(p.Id, p.Name))
                    .ToListAsync(cancellationToken)))
            .WithName("ListPaddocks")
            .WithSummary("Paddock keys and names")
            .ProducesProblem(StatusCodes.Status500InternalServerError);
        return routes;
    }
}
