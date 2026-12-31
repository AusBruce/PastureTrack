using System.Globalization;

namespace PastureTrack.Api.Infrastructure;

/// <summary>Reads request values sent as text, so that every error is reported per field.</summary>
internal static class QueryValues
{
    /// <summary>A blank value is treated as absent.</summary>
    public static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>A whole number from 1, or null. A value outside the range is added to the errors.</summary>
    public static long? Number(string field, string? value, long maximum, Dictionary<string, string[]> errors)
    {
        if (Blank(value) is not { } text)
        {
            return null;
        }

        if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number >= 1 && number <= maximum)
        {
            return number;
        }

        errors[field] = [maximum == long.MaxValue ? "Use a positive whole number." : $"Use a whole number from 1 to {maximum}."];
        return null;
    }

    /// <summary>Matches a name, ignoring case. Numeric values, which the enum parser accepts, are refused.</summary>
    public static T? Choice<T>(string field, string? value, Dictionary<string, string[]> errors)
        where T : struct, Enum
    {
        if (Blank(value) is not { } text)
        {
            return null;
        }

        foreach (var option in Enum.GetValues<T>())
        {
            if (string.Equals(option.ToString(), text, StringComparison.OrdinalIgnoreCase))
            {
                return option;
            }
        }

        errors[field] = [Allowed<T>()];
        return null;
    }

    public static string Allowed<T>()
        where T : struct, Enum => $"Use one of: {string.Join(", ", Enum.GetNames<T>())}.";
}
