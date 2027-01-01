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
        TryReadBoundary(BoundaryJson) ?? throw new InvalidOperationException("The stored boundary cannot be read.");

    /// <summary>
    /// The stored vertices, or null if they cannot be drawn: unreadable, a coordinate missing or out of
    /// range, or fewer than three distinct points. A missing value is never taken as zero.
    /// </summary>
    public static IReadOnlyList<GeoCoordinate>? TryReadBoundary(string boundaryJson)
    {
        try
        {
            var stored = JsonSerializer.Deserialize<Vertex?[]>(boundaryJson, JsonSerializerOptions.Web);
            if (stored is null || stored.Any(v => v is not { Latitude: not null, Longitude: not null }))
            {
                return null;
            }

            GeoCoordinate[] vertices = [.. stored.Select(v => new GeoCoordinate(v!.Latitude!.Value, v.Longitude!.Value))];
            return vertices.Distinct().Count() < 3 ? null : vertices;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private sealed record Vertex(double? Latitude, double? Longitude);
}
