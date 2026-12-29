using System.Diagnostics;

namespace PastureTrack.Api.Infrastructure;

public static class ProblemDetailsExtensions
{
    /// <summary>
    /// Problem Details whose <c>traceId</c> equals the <c>TraceId</c> in the log scope,
    /// so that an error response can be traced to its log entries (NFR-009).
    /// </summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = context =>
                context.ProblemDetails.Extensions["traceId"] =
                    Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier);
}
