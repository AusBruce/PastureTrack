namespace PastureTrack.Api.Infrastructure;

public static class LoggingExtensions
{
    /// <summary>
    /// JSON console logs with UTC timestamps (NFR-009). Scopes carry the request and trace IDs.
    /// Log levels come from configuration.
    /// </summary>
    public static ILoggingBuilder AddStructuredConsole(this ILoggingBuilder logging)
    {
        logging.ClearProviders();
        logging.AddJsonConsole(options =>
        {
            options.IncludeScopes = true;
            options.UseUtcTimestamp = true;
            options.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
        });

        return logging;
    }
}
