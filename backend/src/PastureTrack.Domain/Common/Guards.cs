namespace PastureTrack.Domain;

internal static class Text
{
    public static string Required(string? input, string name, int maxLength)
    {
        var value = input?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > maxLength)
        {
            throw new ArgumentException($"A value of 1 to {maxLength} characters is required.", name);
        }

        return value;
    }

    public static string? Optional(string? input, string name, int maxLength) =>
        string.IsNullOrWhiteSpace(input) ? null : Required(input, name, maxLength);
}

internal static class Utc
{
    /// <summary>All timestamps are UTC (BR-012).</summary>
    public static DateTime Required(DateTime value, string name) =>
        value.Kind == DateTimeKind.Utc ? value : throw new ArgumentException("The time must be UTC.", name);
}
