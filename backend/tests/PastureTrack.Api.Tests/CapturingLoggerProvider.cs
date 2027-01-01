using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace PastureTrack.Api.Tests;

internal sealed record LogEntry(LogLevel Level, IReadOnlyDictionary<string, string?> Scope)
{
    public string Message { get; init; } = "";
}

/// <summary>Records each log entry with the values of its active scopes.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(this);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(CapturingLoggerProvider provider) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => provider._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var values = new Dictionary<string, string?>();
            provider._scopes.ForEachScope((scope, target) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    foreach (var (key, value) in pairs)
                    {
                        target[key] = value?.ToString();
                    }
                }
            }, values);

            provider.Entries.Enqueue(new LogEntry(logLevel, values) { Message = formatter(state, exception) });
        }
    }
}
