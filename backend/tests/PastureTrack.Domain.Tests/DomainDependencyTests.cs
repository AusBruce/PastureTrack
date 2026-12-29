using System.Xml.Linq;

namespace PastureTrack.Domain.Tests;

/// <summary>Keeps the Domain project free of web and persistence dependencies (NFR-003).</summary>
public sealed class DomainDependencyTests
{
    // NetTopologySuite is the one library the architecture allows in Domain.
    private static readonly string[] AllowedPackages = ["NetTopologySuite"];

    [Fact]
    public void Domain_project_has_only_allowed_dependencies()
    {
        var project = XDocument.Load(FindDomainProject());

        Assert.Equal("Microsoft.NET.Sdk", project.Root?.Attribute("Sdk")?.Value);
        Assert.Empty(project.Descendants("FrameworkReference"));
        Assert.Empty(project.Descendants("ProjectReference"));
        Assert.Empty(project.Descendants("Reference"));
        Assert.All(
            project.Descendants("PackageReference"),
            reference => Assert.Contains(reference.Attribute("Include")?.Value, AllowedPackages));
    }

    private static string FindDomainProject()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PastureTrack.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "src", "PastureTrack.Domain", "PastureTrack.Domain.csproj");
    }
}
