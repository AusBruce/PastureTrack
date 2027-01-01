using PastureTrack.Api.Infrastructure;

namespace PastureTrack.Api.Features.Assignments;

/// <summary>The query string as sent. Everything is text, so that every error is reported per field.</summary>
public sealed record AssignmentHistoryParameters(string? LivestockId, string? DeviceId, string? Page, string? PageSize);

/// <summary>A validated request for the history of one animal or of one collar, never both.</summary>
public sealed record AssignmentHistoryQuery(long? LivestockId, long? DeviceId, int Page, int PageSize)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1_000_000;

    /// <summary>A blank parameter is treated as absent.</summary>
    public static AssignmentHistoryQuery? Parse(
        AssignmentHistoryParameters raw, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(raw);
        errors = [];
        var livestockId = QueryValues.Number("livestockId", raw.LivestockId, long.MaxValue, errors);
        var deviceId = QueryValues.Number("deviceId", raw.DeviceId, long.MaxValue, errors);
        var page = QueryValues.Number("page", raw.Page, MaxPage, errors) ?? 1;
        var pageSize = QueryValues.Number("pageSize", raw.PageSize, MaxPageSize, errors) ?? DefaultPageSize;

        if ((QueryValues.Blank(raw.LivestockId) is null) == (QueryValues.Blank(raw.DeviceId) is null))
        {
            errors["livestockId"] = ["Send either livestockId or deviceId."];
        }

        return errors.Count > 0
            ? null
            : new AssignmentHistoryQuery(livestockId, deviceId, (int)page, (int)pageSize);
    }
}

/// <summary>The animal or collar whose history was asked for.</summary>
/// <param name="Id">Its key.</param>
/// <param name="Identifier">The farm's identifier.</param>
/// <param name="Name">The animal's name or the collar's label, or null.</param>
/// <param name="ArchivedAt">When the animal was archived. Always null for a collar.</param>
public sealed record AssignmentHistorySubject(long Id, string Identifier, string? Name, DateTime? ArchivedAt);

/// <summary>One period for which one collar was on one animal.</summary>
/// <param name="Id">Key of the assignment.</param>
/// <param name="LivestockId">The animal.</param>
/// <param name="LivestockIdentifier">Its identifier.</param>
/// <param name="LivestockName">Its name, or null.</param>
/// <param name="DeviceId">The collar.</param>
/// <param name="DeviceIdentifier">Its identifier.</param>
/// <param name="DeviceLabel">Its label, or null.</param>
/// <param name="StartedAt">Included in the period.</param>
/// <param name="EndedAt">Not included in the period; null while it is current.</param>
public sealed record AssignmentHistoryItem(
    long Id,
    long LivestockId,
    string LivestockIdentifier,
    string? LivestockName,
    long DeviceId,
    string DeviceIdentifier,
    string? DeviceLabel,
    DateTime StartedAt,
    DateTime? EndedAt);

/// <param name="Subject">Whose history this is.</param>
/// <param name="TimeZone">The farm's IANA timezone, for showing the times (BR-012).</param>
/// <param name="Items">Newest first.</param>
/// <param name="Page">The page asked for.</param>
/// <param name="PageSize">The most items a page holds.</param>
/// <param name="TotalCount">Every assignment of the subject, not just this page.</param>
public sealed record AssignmentHistoryResponse(
    AssignmentHistorySubject Subject,
    string TimeZone,
    IReadOnlyList<AssignmentHistoryItem> Items,
    int Page,
    int PageSize,
    int TotalCount);
