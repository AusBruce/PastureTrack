using PastureTrack.Api.Infrastructure;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Paddocks;

/// <summary>One corner as sent. Nullable, so that a missing value is never read as zero.</summary>
public sealed record VertexRequest(double? Latitude, double? Longitude);

/// <summary>A new paddock, or a change to one, as sent.</summary>
/// <param name="Name">Unique on the farm, retired paddocks included.</param>
/// <param name="Boundary">The corners in drawing order. The first need not be repeated at the end.</param>
/// <param name="Version">Required for a change: the version the caller was shown.</param>
public sealed record SavePaddockRequest(string? Name, IReadOnlyList<VertexRequest?>? Boundary, int? Version);

/// <summary>A validated name and boundary.</summary>
public sealed record PaddockValues(string Name, IReadOnlyList<GeoCoordinate> Boundary)
{
    public static PaddockValues? Parse(SavePaddockRequest request, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        errors = [];

        var name = QueryValues.Blank(request.Name);
        if (name is null)
        {
            errors["name"] = ["Enter a paddock name."];
        }
        else if (name.Length > Paddock.NameMaxLength)
        {
            errors["name"] = [$"Use at most {Paddock.NameMaxLength} characters."];
        }

        var boundary = Corners(request.Boundary, errors);
        return errors.Count > 0 ? null : new PaddockValues(name!, boundary!);
    }

    /// <summary>The open ring, or null with the reason added under <c>boundary</c> or one corner's field.</summary>
    private static IReadOnlyList<GeoCoordinate>? Corners(
        IReadOnlyList<VertexRequest?>? sent, Dictionary<string, string[]> errors)
    {
        // One more than the limit may be the closing repeat. Refused early, before any pairwise work.
        if (sent is null || sent.Count == 0 || sent.Count > PaddockBoundary.MaxVertices + 1)
        {
            errors["boundary"] = [sent is { Count: > 0 }
                ? $"Use at most {PaddockBoundary.MaxVertices} points."
                : "Give at least three different points."];
            return null;
        }

        var corners = new List<GeoCoordinate>(sent.Count);
        for (var i = 0; i < sent.Count; i++)
        {
            var latitude = Within(sent[i]?.Latitude, 90, $"boundary[{i}].latitude", "latitude", errors);
            var longitude = Within(sent[i]?.Longitude, 180, $"boundary[{i}].longitude", "longitude", errors);
            if (latitude is { } north && longitude is { } east)
            {
                corners.Add(new GeoCoordinate(north, east));
            }
        }

        if (corners.Count < sent.Count)
        {
            return null;
        }

        var open = PaddockBoundary.Open(corners);
        if (PaddockBoundary.Problem(open) is { } problem)
        {
            errors["boundary"] = [problem];
            return null;
        }

        return open;
    }

    private static double? Within(
        double? value, int limit, string field, string word, Dictionary<string, string[]> errors)
    {
        // False for NaN as well as for a value out of range.
        if (value is { } number && Math.Abs(number) <= limit)
        {
            return number;
        }

        errors[field] = [$"Enter a {word} from -{limit} to {limit}."];
        return null;
    }
}
