using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Monitoring;

namespace PastureTrack.Api.Features.Map;

/// <summary>Reads for the farm map. Nothing here changes data.</summary>
public static class MapEndpoints
{
    public static IServiceCollection AddMap(this IServiceCollection services)
    {
        services.AddOptions<MapSettings>()
            .BindConfiguration(MapSettings.Section)
            .Validate(
                settings => settings.IsValid(),
                "Map settings are invalid: use https addresses, give attribution for a tile address, "
                + "and a maximum zoom from 1 to 22.")
            .ValidateOnStart();
        return services.AddScoped<GetMapPositionsHandler>().AddScoped<GetMapPaddocksHandler>();
    }

    public static IEndpointRouteBuilder MapFarmMap(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/v1/map/positions", async Task<Ok<MapPositionsResponse>> (
                GetMapPositionsHandler handler, CancellationToken cancellationToken) =>
                TypedResults.Ok(await handler.HandleAsync(cancellationToken)))
            .WithTags("Map")
            .WithName("GetMapPositions")
            .WithSummary("The current position of every animal in the herd that has one")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        routes.MapGet("/api/v1/map/paddocks", async Task<Ok<List<MapPaddock>>> (
                GetMapPaddocksHandler handler, CancellationToken cancellationToken) =>
                TypedResults.Ok(await handler.HandleAsync(cancellationToken)))
            .WithTags("Map")
            .WithName("GetMapPaddocks")
            .WithSummary("Paddock boundaries and how many animals are assigned to each")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        var readOnly = !WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>());
        routes.MapGet("/api/v1/config", Ok<ConfigResponse> (
                IOptions<MapSettings> map, IOptions<MonitoringSettings> monitoring) =>
            {
                var tiles = map.Value;
                return TypedResults.Ok(new ConfigResponse(
                    tiles.TileUrl.Length == 0
                        ? null
                        : new MapTiles(tiles.TileUrl, tiles.Attribution, tiles.AttributionUrl, tiles.MaxZoom),
                    monitoring.Value.MapRefreshSeconds,
                    monitoring.Value.ReconcileSeconds,
                    readOnly));
            })
            .WithTags("Configuration")
            .WithName("GetConfig")
            .WithSummary("The background map, how often to refresh it, and whether this is a read-only demonstration");
        return routes;
    }
}
