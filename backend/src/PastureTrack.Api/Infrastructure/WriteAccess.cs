namespace PastureTrack.Api.Infrastructure;

/// <summary>What this server lets a client change.</summary>
/// <param name="LivestockWrites">Animals can be registered, edited and archived.</param>
/// <param name="DeviceWrites">Collars can be registered and their labels edited.</param>
/// <param name="AssignmentWrites">Collars can be put on animals and taken off.</param>
/// <param name="SimulatorControl">The telemetry simulator can be started, stopped and given scenarios.</param>
/// <param name="PaddockWrites">Paddocks can be created, edited and retired, and animals moved between them.</param>
/// <param name="AlertWrites">Alerts can be acknowledged.</param>
/// <param name="SettingsWrites">The alert thresholds can be changed.</param>
public sealed record CapabilitiesResponse(
    bool LivestockWrites, bool DeviceWrites, bool AssignmentWrites, bool SimulatorControl, bool PaddockWrites,
    bool AlertWrites, bool SettingsWrites);

/// <summary>
/// There is no sign-in, so the server is read-only unless configuration explicitly says otherwise,
/// and that is accepted only in Development (ADR 0008). <see cref="ReadOnlyGuard"/> enforces it;
/// the write routes are also left unregistered, as a second line.
/// </summary>
public static class WriteAccess
{
    public const string Setting = "ReadOnly:Enabled";

    /// <summary>A missing or unreadable setting means read-only.</summary>
    public static bool IsAllowed(IHostEnvironment environment, IConfiguration configuration) =>
        environment.IsDevelopment() && bool.TryParse(configuration[Setting], out var readOnly) && !readOnly;

    /// <summary>
    /// Refuses to start when writing is asked for where it is never allowed, so one stray setting
    /// cannot pass unnoticed on a deployed server (AC-DA1.5, ADR 0008).
    /// </summary>
    public static void RefuseWritableOutsideDevelopment(IHostEnvironment environment, IConfiguration configuration)
    {
        if (!environment.IsDevelopment() && bool.TryParse(configuration[Setting], out var readOnly) && !readOnly)
        {
            throw new InvalidOperationException(
                $"{Setting} is false in the {environment.EnvironmentName} environment. Writing is allowed only in "
                + "Development; remove the setting to start read-only.");
        }
    }

    public static IEndpointRouteBuilder MapCapabilities(this IEndpointRouteBuilder routes)
    {
        var allowed = IsAllowed(
            routes.ServiceProvider.GetRequiredService<IHostEnvironment>(),
            routes.ServiceProvider.GetRequiredService<IConfiguration>());
        routes.MapGet("/api/v1/capabilities", () => TypedResults.Ok(
            new CapabilitiesResponse(allowed, allowed, allowed, allowed, allowed, allowed, allowed)))
            .WithTags("Capabilities")
            .WithName("GetCapabilities")
            .WithSummary("What this server lets a client change");
        return routes;
    }
}
