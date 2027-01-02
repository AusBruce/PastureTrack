using Microsoft.AspNetCore.Http.HttpResults;
using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Features.Alerts;

public static class AlertEndpoints
{
    public static IServiceCollection AddAlerts(this IServiceCollection services) =>
        services.AddScoped<ListAlertsHandler>().AddScoped<AcknowledgeAlertHandler>();

    public static IEndpointRouteBuilder MapAlerts(this IEndpointRouteBuilder routes)
    {
        var alerts = routes.MapGroup("/api/v1/alerts").WithTags("Alerts");

        alerts.MapGet("/", async Task<Results<Ok<AlertListResponse>, ValidationProblem>> (
                [AsParameters] AlertQueryParameters parameters,
                ListAlertsHandler handler,
                CancellationToken cancellationToken) =>
            {
                var query = AlertQuery.Parse(parameters, out var errors);
                return query is null
                    ? TypedResults.ValidationProblem(errors)
                    : TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
            })
            .WithName("ListAlerts")
            .WithSummary("Filter and page the alerts, newest first, resolved ones included")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // Elsewhere the write does not exist: a second line behind the read-only guard.
        if (!WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>()))
        {
            return routes;
        }

        alerts.MapPost("/{id:long}/acknowledge", async Task<Results<Ok<AlertResponse>, ProblemHttpResult>> (
                long id,
                AcknowledgeAlertRequest request,
                AcknowledgeAlertHandler handler,
                CancellationToken cancellationToken) =>
            {
                var (outcome, alert) = await handler.HandleAsync(id, cancellationToken);
                return outcome switch
                {
                    AcknowledgeOutcome.Done => TypedResults.Ok(alert),
                    AcknowledgeOutcome.Resolved => TypedResults.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        type: ProblemTypes.AlertResolved,
                        title: "The alert has already resolved",
                        detail: "It cleared before it was acknowledged, and can no longer be."),
                    _ => TypedResults.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        type: ProblemTypes.AlertNotFound,
                        title: "Alert not found"),
                };
            })
            .WithName("AcknowledgeAlert")
            .WithSummary("Record that an alert has been seen; it stays active until its condition clears")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return routes;
    }
}
