using Microsoft.AspNetCore.Http.HttpResults;
using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Features.Devices;

/// <summary>The query string as sent. Everything is text, so that every error is reported per field.</summary>
public sealed record DeviceQueryParameters(string? Page, string? PageSize);

/// <summary>A validated list request.</summary>
public sealed record DeviceQuery(int Page, int PageSize)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1_000_000;

    public static DeviceQuery? Parse(DeviceQueryParameters raw, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(raw);
        errors = [];
        var page = QueryValues.Number("page", raw.Page, MaxPage, errors) ?? 1;
        var pageSize = QueryValues.Number("pageSize", raw.PageSize, MaxPageSize, errors) ?? DefaultPageSize;
        return errors.Count > 0 ? null : new DeviceQuery((int)page, (int)pageSize);
    }
}

public static class DeviceEndpoints
{
    public static IServiceCollection AddDevices(this IServiceCollection services) =>
        services.AddScoped<ListDevicesHandler>().AddScoped<GetDeviceHandler>();

    public static IEndpointRouteBuilder MapDevices(this IEndpointRouteBuilder routes)
    {
        var devices = routes.MapGroup("/api/v1/devices").WithTags("Devices");

        devices.MapGet("/", async Task<Results<Ok<DeviceListResponse>, ValidationProblem>> (
                [AsParameters] DeviceQueryParameters parameters,
                ListDevicesHandler handler,
                CancellationToken cancellationToken) =>
            {
                var query = DeviceQuery.Parse(parameters, out var errors);
                return query is null
                    ? TypedResults.ValidationProblem(errors)
                    : TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
            })
            .WithName("ListDevices")
            .WithSummary("Page every collar with its wearer, battery and connectivity")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        devices.MapGet("/{id:long}", async Task<Results<Ok<DeviceDetailResponse>, ProblemHttpResult>> (
                long id, GetDeviceHandler handler, CancellationToken cancellationToken) =>
                await handler.HandleAsync(id, cancellationToken) is { } device
                    ? TypedResults.Ok(device)
                    : TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Device not found"))
            .WithName("GetDevice")
            .WithSummary("One collar with its wearer, health and last known location")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);
        return routes;
    }
}
