using System.Globalization;

namespace PastureTrack.Api.Features.Movements;

/// <summary>Times as the farm's clock shows them, which is how a person picks a range (BR-012).</summary>
public static class FarmLocalTime
{
    private static readonly string[] Formats = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"];

    /// <summary>
    /// A UTC instant as a response writes it. A range built from one is taken exactly, which farm-clock
    /// text cannot promise: it has no fractions of a second and shows one hour a year twice.
    /// </summary>
    public static bool TryParseInstant(string text, out DateTime utc) =>
        DateTime.TryParseExact(
            text, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc)
        && utc.Year is >= 2000 and <= 9000;

    /// <summary>A farm-local date and time with no offset, to the minute or the second.</summary>
    public static bool TryParse(string text, out DateTime local, out TimeSpan precision)
    {
        var parsed = DateTime.TryParseExact(
            text, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out local);
        precision = text is { Length: 16 } ? TimeSpan.FromMinutes(1) : TimeSpan.FromSeconds(1);
        // Room to move by a time zone offset and the precision without leaving the calendar.
        return parsed && local.Year is >= 2000 and <= 9000;
    }

    /// <summary>
    /// The instant a farm-local time means. A time the clocks skipped means the instant they jumped.
    /// A time they showed twice means the earlier one at the start of a range and the later one at its
    /// end, so that a range never loses the repeated hour.
    /// </summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone, bool isEnd)
    {
        ArgumentNullException.ThrowIfNull(zone);
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            local = local.AddTicks(-(local.Ticks % TimeSpan.TicksPerMinute));
            while (zone.IsInvalidTime(local))
            {
                local = local.AddMinutes(1);
            }
        }

        if (zone.IsAmbiguousTime(local))
        {
            var offsets = zone.GetAmbiguousTimeOffsets(local);
            var offset = isEnd ? offsets.Min() : offsets.Max();
            return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    public static string Format(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, zone).ToString(Formats[0], CultureInfo.InvariantCulture);
}
