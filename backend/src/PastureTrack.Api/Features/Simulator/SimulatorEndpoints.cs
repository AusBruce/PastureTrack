using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Features.Telemetry;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Simulation;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Simulator;

/// <param name="IntervalSeconds">5 to 600. Absent, the current interval is used.</param>
public sealed record StartSimulatorRequest(int? IntervalSeconds);

/// <param name="DeviceIdentifier">The collar.</param>
/// <param name="Scenario">Normal, BoundaryBreach, LowBattery or Offline.</param>
public sealed record ScenarioRequest(string? DeviceIdentifier, string? Scenario);

/// <summary>The simulator as it is now. All data it produces is simulated (AC-010.5).</summary>
/// <param name="Running">Whether it is reporting on a timer.</param>
/// <param name="IntervalSeconds">Between reports (proposed, Q9).</param>
/// <param name="MinIntervalSeconds">The smallest interval accepted.</param>
/// <param name="MaxIntervalSeconds">The largest interval accepted.</param>
/// <param name="StartedAt">When the current run began, or null.</param>
/// <param name="LastCycleAt">When the last report on the timer finished, or null.</param>
/// <param name="LastCycleFailed">The last report failed; the server log says why.</param>
/// <param name="AcceptedReadings">Stored since the current run began, scenarios included.</param>
/// <param name="RefusedReadings">Rejected or conflicting since then.</param>
/// <param name="Scenarios">Collars not behaving normally.</param>
/// <param name="TimeZone">The farm's IANA timezone (BR-012).</param>
public sealed record SimulatorResponse(
    bool Running,
    int IntervalSeconds,
    int MinIntervalSeconds,
    int MaxIntervalSeconds,
    DateTime? StartedAt,
    DateTime? LastCycleAt,
    bool LastCycleFailed,
    long AcceptedReadings,
    long RefusedReadings,
    IReadOnlyList<ScenarioResponse> Scenarios,
    string TimeZone);

/// <param name="DeviceIdentifier">The collar.</param>
/// <param name="Scenario">BoundaryBreach, LowBattery or Offline.</param>
/// <param name="OfflineAt">
/// For Offline: the collar counts as offline after this instant, the usual threshold after it was last
/// heard from (BR-007). Null for other scenarios, or while nothing dates its silence.
/// </param>
/// <param name="IsPending">An Offline scenario whose threshold has not yet passed.</param>
public sealed record ScenarioResponse(string DeviceIdentifier, string Scenario, DateTime? OfflineAt, bool IsPending);

/// <summary>
/// Operator controls. Reading the state is open; the commands exist only where writes are allowed
/// (ADR 0008). There is no endpoint that accepts telemetry.
/// </summary>
public static class SimulatorEndpoints
{
    public static IServiceCollection AddSimulator(this IServiceCollection services)
    {
        services.AddOptions<SimulatorSettings>()
            .BindConfiguration(SimulatorSettings.Section)
            .Validate(
                s => s.IntervalSeconds is >= SimulatorSettings.MinIntervalSeconds
                    and <= SimulatorSettings.MaxIntervalSeconds,
                "Simulator:IntervalSeconds must be from 5 to 600.")
            .ValidateOnStart();
        services.AddSingleton<TelemetryIngestion>();
        services.AddSingleton<TelemetrySimulator>();
        services.AddHostedService(provider => provider.GetRequiredService<TelemetrySimulator>());
        return services;
    }

    public static IEndpointRouteBuilder MapSimulator(this IEndpointRouteBuilder routes)
    {
        var simulator = routes.MapGroup("/api/v1/simulator").WithTags("Simulator");

        simulator.MapGet("/", async Task<Ok<SimulatorResponse>> (
                TelemetrySimulator service, PastureTrackDbContext context, TimeProvider clock,
                CancellationToken cancellationToken) =>
                TypedResults.Ok(await DescribeAsync(service, context, clock, cancellationToken)))
            .WithName("GetSimulator")
            .WithSummary("Whether the simulator is running, and its scenarios")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        if (!WriteAccess.IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>()))
        {
            return routes;
        }

        simulator.MapPost("/start", async Task<Results<Ok<SimulatorResponse>, ValidationProblem>> (
                StartSimulatorRequest request, TelemetrySimulator service, PastureTrackDbContext context,
                TimeProvider clock, CancellationToken cancellationToken) =>
            {
                if (request.IntervalSeconds is < SimulatorSettings.MinIntervalSeconds
                    or > SimulatorSettings.MaxIntervalSeconds)
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["intervalSeconds"] = ["Use a whole number of seconds from 5 to 600."],
                    });
                }

                service.Start(request.IntervalSeconds);
                return TypedResults.Ok(await DescribeAsync(service, context, clock, cancellationToken));
            })
            .WithName("StartSimulator")
            .WithSummary("Start reporting; safe to repeat")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        simulator.MapPost("/stop", async Task<Ok<SimulatorResponse>> (
                TelemetrySimulator service, PastureTrackDbContext context, TimeProvider clock,
                CancellationToken cancellationToken) =>
            {
                await service.HaltAsync(cancellationToken);
                return TypedResults.Ok(await DescribeAsync(service, context, clock, cancellationToken));
            })
            .WithName("StopSimulator")
            .WithSummary("Stop reporting; nothing more is stored once this has answered")
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        simulator.MapPost("/scenarios",
                async Task<Results<Ok<SimulatorResponse>, ValidationProblem, ProblemHttpResult>> (
                    ScenarioRequest request, TelemetrySimulator service, PastureTrackDbContext context,
                    TimeProvider clock, CancellationToken cancellationToken) =>
                {
                    var errors = new Dictionary<string, string[]>();
                    var scenario = QueryValues.Choice<SimulatorScenario>("scenario", request.Scenario, errors);
                    if (scenario is null && errors.Count == 0)
                    {
                        errors["scenario"] = [QueryValues.Allowed<SimulatorScenario>()];
                    }

                    var identifier = QueryValues.Blank(request.DeviceIdentifier);
                    if (identifier is null || identifier.Length > BusinessIdentifier.MaxLength)
                    {
                        errors["deviceIdentifier"] = ["Give a collar's identifier."];
                    }

                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    return await service.SetScenarioAsync(identifier!, scenario!.Value, cancellationToken) switch
                    {
                        ScenarioOutcome.DeviceNotFound => TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            type: ProblemTypes.DeviceNotFound,
                            title: "There is no such collar"),
                        ScenarioOutcome.NotApplicable => TypedResults.Problem(
                            statusCode: StatusCodes.Status409Conflict,
                            type: ProblemTypes.ScenarioNotApplicable,
                            title: "This collar has no paddock to leave",
                            detail: "It must be on an animal that has an assigned paddock."),
                        _ => TypedResults.Ok(await DescribeAsync(service, context, clock, cancellationToken)),
                    };
                })
            .WithName("SetSimulatorScenario")
            .WithSummary("Make one collar leave its paddock, run low, fall silent or behave normally")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        return routes;
    }

    private static async Task<SimulatorResponse> DescribeAsync(
        TelemetrySimulator service, PastureTrackDbContext context, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var state = service.State();
        var now = clock.GetUtcNow().UtcDateTime;
        var farm = await context.Farms
            .Select(f => new { f.TimeZoneId, f.OfflineMinutes })
            .SingleOrDefaultAsync(cancellationToken);

        var ids = state.Scenarios.Select(s => s.DeviceId).ToList();
        var devices = await context.Devices
            .Where(d => ids.Contains(d.Id))
            .Select(d => new
            {
                d.Id,
                d.DeviceIdentifier,
                d.LastReceivedAt,
                AssignedAt = context.DeviceAssignments
                    .Where(a => a.DeviceId == d.Id && a.EndedAt == null)
                    .Select(a => (DateTime?)a.StartedAt)
                    .SingleOrDefault(),
            })
            .ToDictionaryAsync(d => d.Id, cancellationToken);

        var scenarios = new List<ScenarioResponse>();
        foreach (var active in state.Scenarios)
        {
            if (!devices.TryGetValue(active.DeviceId, out var device))
            {
                continue; // a collar from data since replaced
            }

            // BR-007 and A7: measured from the last receipt, or from assignment if never heard from.
            var offlineAt = active.Scenario == SimulatorScenario.Offline
                ? (device.LastReceivedAt ?? device.AssignedAt)?.AddMinutes(farm?.OfflineMinutes ?? Farm.DefaultOfflineMinutes)
                : null;
            scenarios.Add(new ScenarioResponse(
                device.DeviceIdentifier, active.Scenario.ToString(), offlineAt, offlineAt >= now));
        }

        return new SimulatorResponse(
            state.Running,
            state.IntervalSeconds,
            SimulatorSettings.MinIntervalSeconds,
            SimulatorSettings.MaxIntervalSeconds,
            state.StartedAt,
            state.LastCycleAt,
            state.LastCycleFailed,
            state.AcceptedReadings,
            state.RefusedReadings,
            scenarios,
            farm?.TimeZoneId ?? "UTC");
    }
}
