using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace PastureTrack.Api.Infrastructure;

/// <summary>
/// Serves the built application beside the API, so that a release is one origin. Nothing is
/// registered when the web root holds no application, as in local development.
/// </summary>
public static class WebApplicationFiles
{
    private const string EntryPage = "index.html";

    public static WebApplication MapWebApplication(this WebApplication app)
    {
        if (!app.Environment.WebRootFileProvider.GetFileInfo(EntryPage).Exists)
        {
            return app;
        }

        var files = new StaticFileOptions { OnPrepareResponse = SetCaching };
        app.UseStaticFiles(files);

        // An address under the API or the hub that matches nothing is not a page of the application.
        string[] reads = [HttpMethods.Get, HttpMethods.Head];
        app.MapMethods("/api/{**path}", reads, () => TypedResults.NotFound()).ExcludeFromDescription();
        app.MapMethods("/hubs/{**path}", reads, () => TypedResults.NotFound()).ExcludeFromDescription();

        // Every other address is the application's own, so that a deep link or a refresh opens it.
        app.MapFallbackToFile(EntryPage, files);
        return app;
    }

    // Built files carry a hash of their content in the name; the entry page that names them does not.
    private static void SetCaching(StaticFileResponseContext context) =>
        context.Context.Response.Headers[HeaderNames.CacheControl] =
            context.File.Name == EntryPage ? "no-cache" : "public, max-age=31536000";
}
