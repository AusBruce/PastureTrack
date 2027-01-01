using System.Text.Json;

namespace PastureTrack.Domain;

/// <summary>
/// A named polygon. It is retired, never erased, so that past assignments still say where an animal
/// was; its name stays reserved (proposed answer to Q8).
/// </summary>
public sealed class Paddock
{
    public const int NameMaxLength = 100;

    private Paddock()
    {
    }

    public Paddock(long farmId, string name, IReadOnlyList<GeoCoordinate> boundary)
    {
        FarmId = farmId;
        Name = Text.Required(name, nameof(name), NameMaxLength);
        BoundaryJson = Stored(boundary);
    }

    public long Id { get; private set; }

    public long FarmId { get; private set; }

    public string Name { get; private set; } = "";

    /// <summary>The vertices as an array of named latitude and longitude values.</summary>
    public string BoundaryJson { get; private set; } = "";

    public DateTime? RetiredAt { get; private set; }

    public int Version { get; private set; }

    /// <summary>Replaces the name and boundary. The version moves only when something is different.</summary>
    public bool Revise(string name, IReadOnlyList<GeoCoordinate> boundary)
    {
        if (RetiredAt is not null)
        {
            throw new InvalidOperationException("A retired paddock cannot be edited.");
        }

        var newName = Text.Required(name, nameof(name), NameMaxLength);
        var newBoundary = Stored(boundary);
        if (string.Equals(newName, Name, StringComparison.Ordinal)
            && string.Equals(newBoundary, BoundaryJson, StringComparison.Ordinal))
        {
            return false;
        }

        Name = newName;
        BoundaryJson = newBoundary;
        Version++;
        return true;
    }

    /// <summary>
    /// Takes the paddock out of use. Whether animals are still assigned to it is for the caller to
    /// check in the same transaction (BR-011). The first time is kept.
    /// </summary>
    public void Retire(DateTime at)
    {
        Utc.Required(at, nameof(at));
        if (RetiredAt is not null)
        {
            return;
        }

        RetiredAt = at;
        Version++;
    }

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

    private static string Stored(IReadOnlyList<GeoCoordinate> boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        var open = PaddockBoundary.Open(boundary);
        return PaddockBoundary.Problem(open) is { } problem
            ? throw new ArgumentException(problem, nameof(boundary))
            : JsonSerializer.Serialize(open, JsonSerializerOptions.Web);
    }

    private sealed record Vertex(double? Latitude, double? Longitude);
}
