using System.Globalization;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Livestock;

public enum LivestockSort
{
    Identifier,
    Name,
    Paddock,
}

public enum AlertState
{
    Active,
    None,
}

/// <summary>The query string as sent. Everything is text, so that every error is reported per field.</summary>
public sealed record LivestockQueryParameters(
    string? Search,
    string? PaddockId,
    string? Type,
    string? CollarStatus,
    string? AlertState,
    string? Sort,
    string? Page,
    string? PageSize);

/// <summary>A validated list request.</summary>
public sealed record LivestockQuery(
    string? Search,
    long? PaddockId,
    LivestockType? Type,
    CollarStatus? CollarStatus,
    AlertState? AlertState,
    LivestockSort Sort,
    bool Descending,
    int Page,
    int PageSize)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1_000_000;
    public const int SearchMaxLength = 100;

    /// <summary>A blank parameter is treated as absent.</summary>
    public static LivestockQuery? Parse(LivestockQueryParameters raw, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var found = new Dictionary<string, string[]>();
        errors = found;

        var search = Blank(raw.Search);
        if (search?.Length > SearchMaxLength)
        {
            found["search"] = [$"Use at most {SearchMaxLength} characters."];
        }

        var paddockId = Number("paddockId", raw.PaddockId, long.MaxValue, found);
        var type = Choice<LivestockType>("type", raw.Type, found);
        var collarStatus = Choice<CollarStatus>("collarStatus", raw.CollarStatus, found);
        var alertState = Choice<AlertState>("alertState", raw.AlertState, found);
        var page = Number("page", raw.Page, MaxPage, found) ?? 1;
        var pageSize = Number("pageSize", raw.PageSize, MaxPageSize, found) ?? DefaultPageSize;

        var sortText = Blank(raw.Sort) ?? "identifier";
        var descending = sortText.StartsWith('-');
        var sort = Choice<LivestockSort>("sort", descending ? sortText[1..] : sortText, found);
        if (sort is null && !found.ContainsKey("sort"))
        {
            found["sort"] = [Allowed<LivestockSort>()];
        }

        return found.Count > 0
            ? null
            : new LivestockQuery(
                search, paddockId, type, collarStatus, alertState, sort!.Value, descending, (int)page, (int)pageSize);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static long? Number(string field, string? value, long maximum, Dictionary<string, string[]> errors)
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
    private static T? Choice<T>(string field, string? value, Dictionary<string, string[]> errors)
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

    private static string Allowed<T>()
        where T : struct, Enum => $"Use one of: {string.Join(", ", Enum.GetNames<T>())}.";
}
