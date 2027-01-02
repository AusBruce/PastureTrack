using Microsoft.AspNetCore.Mvc;

namespace PastureTrack.Api.Infrastructure;

/// <summary>
/// The one guard of a read-only server (DA-001, ADR 0008). It runs before routing and refuses every
/// method that is not safe, so a new endpoint or an unknown path is refused without being listed
/// anywhere. Only the exact requests SignalR needs to hold a connection are let through, and the
/// hub has no method a client could call with them.
/// </summary>
public static partial class ReadOnlyGuard
{
    public static WebApplication UseReadOnlyGuard(this WebApplication app)
    {
        if (WriteAccess.IsAllowed(app.Environment, app.Configuration))
        {
            return app;
        }

        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ReadOnlyGuard));
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (IsPermitted(request.Method, request.Path.Value))
            {
                await next(context);
                return;
            }

            LogRefused(logger, request.Method, request.Path.Value);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            var problem = new ProblemDetails
            {
                Type = ProblemTypes.ReadOnly,
                Title = "This is a read-only demonstration",
                Detail = "Nothing can be changed here. The request was refused and nothing was done.",
                Status = StatusCodes.Status403Forbidden,
            };
            var writer = context.RequestServices.GetRequiredService<IProblemDetailsService>();
            if (!await writer.TryWriteAsync(new() { HttpContext = context, ProblemDetails = problem }))
            {
                // The client asked for something other than JSON; it is still told why.
                await context.Response.WriteAsJsonAsync(
                    problem, options: null, "application/problem+json", context.RequestAborted);
            }
        });
        return app;
    }

    /// <summary>Methods and paths are compared exactly: anything else about the hub is refused.</summary>
    private static bool IsPermitted(string method, string? path) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)
        || (method, path) is
            ("POST", "/hubs/monitoring/negotiate") or
            ("POST", "/hubs/monitoring") or
            ("DELETE", "/hubs/monitoring");

    [LoggerMessage(LogLevel.Information, "Read-only: refused {Method} {Path}.")]
    private static partial void LogRefused(ILogger logger, string method, string? path);
}
