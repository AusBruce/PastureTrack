namespace PastureTrack.Api.Features.Map;

/// <summary>
/// The background map, from the <c>Map</c> configuration section, so that the provider can be changed
/// without a build. An empty <see cref="TileUrl"/> shows no background.
/// </summary>
public sealed class MapSettings
{
    public const string Section = "Map";

    public string TileUrl { get; set; } = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";

    public string Attribution { get; set; } = "© OpenStreetMap contributors";

    public string AttributionUrl { get; set; } = "https://www.openstreetmap.org/copyright";

    public int MaxZoom { get; set; } = 19;

    /// <summary>Only HTTPS is accepted, for the tiles and for the link.</summary>
    internal bool IsValid() =>
        (TileUrl.Length == 0 || TileUrl.StartsWith("https://", StringComparison.Ordinal))
        && (AttributionUrl.Length == 0 || AttributionUrl.StartsWith("https://", StringComparison.Ordinal))
        && (TileUrl.Length == 0 || Attribution.Length > 0)
        && MaxZoom is >= 1 and <= 22;
}
