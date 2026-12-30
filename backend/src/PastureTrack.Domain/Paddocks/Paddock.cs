using System.Text.Json;

namespace PastureTrack.Domain;

/// <summary>A named polygon. Self-intersection checks arrive with paddock editing.</summary>
public sealed class Paddock
{
    public const int NameMaxLength = 100;

    private Paddock()
    {
    }

    public Paddock(long farmId, string name, IReadOnlyList<GeoCoordinate> boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        if (boundary.Distinct().Count() < 3)
        {
            throw new ArgumentException("A boundary needs at least three distinct points.", nameof(boundary));
        }

        FarmId = farmId;
        Name = Text.Required(name, nameof(name), NameMaxLength);
        BoundaryJson = JsonSerializer.Serialize(boundary, JsonSerializerOptions.Web);
    }

    public long Id { get; private set; }

    public long FarmId { get; private set; }

    public string Name { get; private set; } = "";

    /// <summary>The vertices as an array of named latitude and longitude values.</summary>
    public string BoundaryJson { get; private set; } = "";

    public int Version { get; private set; }

    public IReadOnlyList<GeoCoordinate> Boundary() =>
        [.. JsonSerializer.Deserialize<Vertex[]>(BoundaryJson, JsonSerializerOptions.Web)!
            .Select(v => new GeoCoordinate(v.Latitude, v.Longitude))];

    private sealed record Vertex(double Latitude, double Longitude);
}
