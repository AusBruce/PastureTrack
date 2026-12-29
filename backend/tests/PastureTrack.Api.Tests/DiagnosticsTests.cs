using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace PastureTrack.Api.Tests;

public sealed class DiagnosticsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unknown_path_returns_problem_details_with_trace_id()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/does-not-exist", Cancellation);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Unhandled_error_is_safe_and_traceable_to_the_log(string environment)
    {
        using var logs = new CapturingLoggerProvider();
        // The health service is replaced to force a failure without adding a test-only endpoint.
        using var failing = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<HealthCheckService, ThrowingHealthCheckService>());
        });
        using var client = failing.CreateClient();

        using var response = await client.GetAsync("/health", Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        using var problem = JsonDocument.Parse(body);
        var traceId = problem.RootElement.GetProperty("traceId").GetString();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(ThrowingHealthCheckService.SensitiveMessage, body);
        Assert.DoesNotContain(nameof(InvalidOperationException), body);
        var error = Assert.Single(logs.Entries, e => e.Level == LogLevel.Error);
        Assert.Equal(traceId, error.Scope["TraceId"]);
    }

    [Fact]
    public void Console_logs_are_json_with_utc_timestamps_and_scopes()
    {
        var console = factory.Services.GetRequiredService<IOptions<ConsoleLoggerOptions>>().Value;
        var json = factory.Services.GetRequiredService<IOptionsMonitor<JsonConsoleFormatterOptions>>().CurrentValue;

        Assert.Equal(ConsoleFormatterNames.Json, console.FormatterName);
        Assert.True(json.UseUtcTimestamp);
        Assert.True(json.IncludeScopes);
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApi_document_is_served_only_in_Development(string environment, HttpStatusCode expected)
    {
        using var configured = factory.WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        using var client = configured.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json", Cancellation);

        Assert.Equal(expected, response.StatusCode);
    }

    private sealed class ThrowingHealthCheckService : HealthCheckService
    {
        public const string SensitiveMessage = "sensitive-internal-detail";

        public override Task<HealthReport> CheckHealthAsync(
            Func<HealthCheckRegistration, bool>? predicate, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(SensitiveMessage);
    }
}
