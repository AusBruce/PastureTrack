using System.Reflection;

namespace PastureTrack.Api.Infrastructure;

/// <summary>Records which build started and whether it accepts changes (NFR-009).</summary>
public static partial class StartupLog
{
    /// <summary>The version, with the source commit after a plus sign when the build recorded it.</summary>
    public static string Version { get; } =
        typeof(StartupLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";

    public static void LogStart(this WebApplication app) => LogStarting(
        app.Logger,
        Version,
        app.Environment.EnvironmentName,
        !WriteAccess.IsAllowed(app.Environment, app.Configuration));

    [LoggerMessage(LogLevel.Critical, "PastureTrack could not start or stopped unexpectedly.")]
    public static partial void LogFailure(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "PastureTrack {Version} starting in {Environment}; read-only: {ReadOnly}.")]
    private static partial void LogStarting(ILogger logger, string version, string environment, bool readOnly);
}
