using Microsoft.AspNetCore.Http.HttpResults;

namespace PastureTrack.Api.Features.Dashboard;

public static class DashboardEndpoints
{
    public static IServiceCollection AddDashboard(this IServiceCollection services) =>
        services.AddScoped<GetDashboardHandler>();

    public static IEndpointRouteBuilder MapDashboard(this IEndpointRouteBuilder routes)
    {
        routes.MapGroup("/api/v1/dashboard")
            .WithTags("Dashboard")
            .MapGet("/", async Task<Ok<DashboardResponse>> (
                GetDashboardHandler handler, CancellationToken cancellationToken) =>
                TypedResults.Ok(await handler.HandleAsync(cancellationToken)))
            .WithName("GetDashboard")
            .WithSummary("Headline livestock, active alert and collar health counts")
            .ProducesProblem(StatusCodes.Status500InternalServerError);
        return routes;
    }
}
