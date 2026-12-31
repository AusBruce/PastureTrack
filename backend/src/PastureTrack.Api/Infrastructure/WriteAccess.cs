namespace PastureTrack.Api.Infrastructure;

/// <summary>What this server lets a client change.</summary>
/// <param name="LivestockWrites">Animals can be registered and edited.</param>
public sealed record CapabilitiesResponse(bool LivestockWrites);

/// <summary>
/// There is no sign-in, so writing is accepted only in Development. PT-035 replaces this with the
/// fail-closed read-only guard (DA-001).
/// </summary>
public static class WriteAccess
{
    public static bool IsAllowed(IHostEnvironment environment) => environment.IsDevelopment();

    public static IEndpointRouteBuilder MapCapabilities(this IEndpointRouteBuilder routes)
    {
        var allowed = IsAllowed(routes.ServiceProvider.GetRequiredService<IHostEnvironment>());
        routes.MapGet("/api/v1/capabilities", () => TypedResults.Ok(new CapabilitiesResponse(allowed)))
            .WithTags("Capabilities")
            .WithName("GetCapabilities")
            .WithSummary("What this server lets a client change");
        return routes;
    }
}
