using Microsoft.AspNetCore.Http.HttpResults;
using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Features.Devices;

/// <summary>Whether a collar is on an animal now.</summary>
public enum AssignmentState
{
    Unassigned,
    Assigned,
}

/// <summary>The query string as sent. Everything is text, so that every error is reported per field.</summary>
public sealed record DeviceQueryParameters(string? Page, string? PageSize, string? Search, string? Assignment);

/// <summary>A validated list request.</summary>
public sealed record DeviceQuery(int Page, int PageSize, string? Search = null, AssignmentState? Assignment = null)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1_000_000;
    public const int SearchMaxLength = 100;

    public static DeviceQuery? Parse(DeviceQueryParameters raw, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(raw);
        errors = [];
        var page = QueryValues.Number("page", raw.Page, MaxPage, errors) ?? 1;
        var pageSize = QueryValues.Number("pageSize", raw.PageSize, MaxPageSize, errors) ?? DefaultPageSize;
        var search = QueryValues.Blank(raw.Search);
        if (search?.Length > SearchMaxLength)
        {
            errors["search"] = [$"Use at most {SearchMaxLength} characters."];
        }

        var assignment = QueryValues.Choice<AssignmentState>("assignment", raw.Assignment, errors);
        return errors.Count > 0 ? null : new DeviceQuery((int)page, (int)pageSize, search, assignment);
    }
}

public static class DeviceEndpoints
{
    public static IServiceCollection AddDevices(this IServiceCollection services) =>
        services.AddScoped<ListDevicesHandler>()
            .AddScoped<GetDeviceHandler>()
            .AddScoped<RegisterDeviceHandler>()
            .AddScoped<UpdateDeviceHandler>();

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
            .WithSummary("Search, filter and page the collars with their wearer, battery and connectivity")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        devices.MapGet("/{id:long}", async Task<Results<Ok<DeviceDetailResponse>, ProblemHttpResult>> (
                long id, GetDeviceHandler handler, CancellationToken cancellationToken) =>
                await handler.HandleAsync(id, cancellationToken) is { } device
                    ? TypedResults.Ok(device)
                    : NotFound())
            .WithName("GetDevice")
            .WithSummary("One collar with its wearer, health and last known location")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // As for livestock: elsewhere the routes do not exist, so a write is a 405 (PT-035 will guard).
        if (WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>()))
        {
            MapWrites(devices);
        }

        return routes;
    }

    private static void MapWrites(RouteGroupBuilder devices)
    {
        devices.MapPost("/", async Task<Results<Created<DeviceRecordResponse>, ValidationProblem, ProblemHttpResult>> (
                RegisterDeviceRequest request,
                RegisterDeviceHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (NewDevice.Parse(request, out var errors) is not { } valid)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var result = await handler.HandleAsync(valid, cancellationToken);
                return result.Outcome switch
                {
                    RegisterDeviceOutcome.Registered =>
                        TypedResults.Created($"/api/v1/devices/{result.Device!.Id}", result.Device),
                    RegisterDeviceOutcome.DuplicateIdentifier => DuplicateIdentifier(result.ExistingId),
                    _ => Conflict(ProblemTypes.FarmMissing, "There is no farm to register devices on"),
                };
            })
            .WithName("RegisterDevice")
            .WithSummary("Register a collar")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        devices.MapPut("/{id:long}", async Task<Results<Ok<DeviceRecordResponse>, ValidationProblem, ProblemHttpResult>> (
                long id,
                UpdateDeviceRequest request,
                UpdateDeviceHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (DeviceChange.Parse(request, out var errors) is not { } change)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var (outcome, device) = await handler.HandleAsync(id, change, cancellationToken);
                return outcome switch
                {
                    UpdateDeviceOutcome.Updated => TypedResults.Ok(device),
                    UpdateDeviceOutcome.NotFound => NotFound(),
                    _ => Conflict(ProblemTypes.VersionConflict, "The device was changed by someone else"),
                };
            })
            .WithName("UpdateDevice")
            .WithSummary("Change the label of a collar")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static ProblemHttpResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Device not found");

    private static ProblemHttpResult Conflict(string type, string title) =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, type: type, title: title);

    private static ProblemHttpResult DuplicateIdentifier(long? existingId)
    {
        const string message = "This device ID is already in use.";
        return TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: ProblemTypes.DuplicateIdentifier,
            title: "Device ID already in use",
            extensions: new Dictionary<string, object?>
            {
                ["errors"] = new Dictionary<string, string[]> { ["identifier"] = [message] },
                ["existingDeviceId"] = existingId,
            });
    }
}
