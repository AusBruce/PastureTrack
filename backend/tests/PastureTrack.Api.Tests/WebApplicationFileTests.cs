using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PastureTrack.Api.Tests;

/// <summary>PT-027: a release serves the built application from the API's own origin.</summary>
public sealed class WebApplicationFileTests : IDisposable
{
    private const string Page = "<!doctype html><title>Built application</title>";
    private const string Script = "console.log('built');";

    private readonly ApiFactory _api = new();
    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("pasturetrack-web-");
    private readonly WebApplicationFactory<Program> _published;

    public WebApplicationFileTests()
    {
        File.WriteAllText(Path.Combine(_webRoot.FullName, "index.html"), Page);
        File.WriteAllText(Path.Combine(_webRoot.FullName, "main-ABC123.js"), Script);
        _published = _api.WithWebHostBuilder(builder => builder.UseWebRoot(_webRoot.FullName));
    }

    public void Dispose()
    {
        _published.Dispose();
        _api.Dispose();
        _webRoot.Delete(recursive: true);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/dashboard")]
    [InlineData("/livestock/42/movements?from=2027-01-01")]
    public async Task Every_address_of_the_application_opens_its_entry_page(string path)
    {
        var response = await _published.CreateClient().GetAsync(path, Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Page, await response.Content.ReadAsStringAsync(Cancel));
        // Never cached: it names the files of the release being served.
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task A_built_file_is_served_and_may_be_kept()
    {
        var response = await _published.CreateClient().GetAsync("/main-ABC123.js", Cancel);

        Assert.Equal(Script, await response.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromDays(365), response.Headers.CacheControl?.MaxAge);
    }

    [Theory]
    [InlineData("/api/v1/nothing")]
    [InlineData("/api/v1/livestock/none/at/all")]
    [InlineData("/hubs/other")]
    [InlineData("/missing-file.js")]
    public async Task An_unknown_api_address_or_file_is_not_found_rather_than_the_entry_page(string path)
    {
        var response = await _published.CreateClient().GetAsync(path, Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Built application", await response.Content.ReadAsStringAsync(Cancel));
    }

    [Fact]
    public async Task The_api_and_the_health_check_answer_as_before()
    {
        var client = _published.CreateClient();

        var health = await client.GetAsync("/health", Cancel);
        var config = await client.GetAsync("/api/v1/config", Cancel);

        Assert.Equal("Healthy", await health.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("application/json", config.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Without_a_built_application_an_address_is_simply_not_found()
    {
        var response = await _api.CreateClient().GetAsync("/dashboard", Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;
}
