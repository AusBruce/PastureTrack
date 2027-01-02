using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;

namespace PastureTrack.Api.Features.Settings;

public static class SettingsEndpoints
{
    public static IServiceCollection AddFarmSettings(this IServiceCollection services) =>
        services.AddScoped<ChangeThresholdsHandler>();

    public static IEndpointRouteBuilder MapFarmSettings(this IEndpointRouteBuilder routes)
    {
        var settings = routes.MapGroup("/api/v1/settings").WithTags("Settings");

        settings.MapGet("/thresholds", async Task<Results<Ok<ThresholdsResponse>, ProblemHttpResult>> (
                PastureTrackDbContext context, CancellationToken cancellationToken) =>
                await context.Farms.AsNoTracking().OrderBy(f => f.Id).FirstOrDefaultAsync(cancellationToken)
                    is { } farm
                    ? TypedResults.Ok(ThresholdsResponse.From(farm))
                    : NoFarm())
            .WithName("GetThresholds")
            .WithSummary("When a battery counts as low and a silent collar as offline")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // Elsewhere the write does not exist.
        if (!WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>()))
        {
            return routes;
        }

        settings.MapPut("/thresholds", async Task<Results<Ok<ThresholdsResponse>, ValidationProblem, ProblemHttpResult>> (
                SaveThresholdsRequest request,
                ChangeThresholdsHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (ThresholdValues.Parse(request, out var errors) is not { } values)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var (outcome, thresholds) = await handler.HandleAsync(values, cancellationToken);
                return outcome switch
                {
                    ThresholdsOutcome.Saved => TypedResults.Ok(thresholds),
                    ThresholdsOutcome.VersionConflict => TypedResults.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        type: ProblemTypes.VersionConflict,
                        title: "The thresholds were changed by someone else"),
                    _ => NoFarm(),
                };
            })
            .WithName("SaveThresholds")
            .WithSummary("Change the thresholds and judge every collar by them at once")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return routes;
    }

    private static ProblemHttpResult NoFarm() => TypedResults.Problem(
        statusCode: StatusCodes.Status409Conflict,
        type: ProblemTypes.FarmMissing,
        title: "There is no farm to hold settings");
}
