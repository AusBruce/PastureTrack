using PastureTrack.Api.Infrastructure;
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

        var search = QueryValues.Blank(raw.Search);
        if (search?.Length > SearchMaxLength)
        {
            found["search"] = [$"Use at most {SearchMaxLength} characters."];
        }

        var paddockId = QueryValues.Number("paddockId", raw.PaddockId, long.MaxValue, found);
        var type = QueryValues.Choice<LivestockType>("type", raw.Type, found);
        var collarStatus = QueryValues.Choice<CollarStatus>("collarStatus", raw.CollarStatus, found);
        var alertState = QueryValues.Choice<AlertState>("alertState", raw.AlertState, found);
        var page = QueryValues.Number("page", raw.Page, MaxPage, found) ?? 1;
        var pageSize = QueryValues.Number("pageSize", raw.PageSize, MaxPageSize, found) ?? DefaultPageSize;

        var sortText = QueryValues.Blank(raw.Sort) ?? "identifier";
        var descending = sortText.StartsWith('-');
        var sort = QueryValues.Choice<LivestockSort>("sort", descending ? sortText[1..] : sortText, found);
        if (sort is null && !found.ContainsKey("sort"))
        {
            found["sort"] = [QueryValues.Allowed<LivestockSort>()];
        }

        return found.Count > 0
            ? null
            : new LivestockQuery(
                search, paddockId, type, collarStatus, alertState, sort!.Value, descending, (int)page, (int)pageSize);
    }
}
