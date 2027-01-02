using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Alerts;

/// <summary>Derived from the two times; never stored (ADR 0007). Active is both of the first two.</summary>
public enum AlertStatus
{
    Open,
    Acknowledged,
    Resolved,
}

public enum AlertStatusFilter
{
    Open,
    Acknowledged,
    Resolved,
    Active,
}

/// <summary>The query string as sent. Everything is text, so that every error is reported per field.</summary>
public sealed record AlertQueryParameters(string? Type, string? Status, string? Page, string? PageSize);

/// <summary>A validated list request.</summary>
public sealed record AlertQuery(int Page, int PageSize, AlertType? Type = null, AlertStatusFilter? Status = null)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1_000_000;

    public static AlertQuery? Parse(AlertQueryParameters raw, out Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(raw);
        errors = [];
        var page = QueryValues.Number("page", raw.Page, MaxPage, errors) ?? 1;
        var pageSize = QueryValues.Number("pageSize", raw.PageSize, MaxPageSize, errors) ?? DefaultPageSize;
        var type = QueryValues.Choice<AlertType>("type", raw.Type, errors);
        var status = QueryValues.Choice<AlertStatusFilter>("status", raw.Status, errors);
        return errors.Count > 0 ? null : new AlertQuery((int)page, (int)pageSize, type, status);
    }
}

/// <summary>The animal or collar an alert is about.</summary>
/// <param name="Kind"><c>Livestock</c> or <c>Device</c>.</param>
/// <param name="Id">Its key.</param>
/// <param name="Identifier">Its identifier.</param>
/// <param name="Name">The animal's name or the collar's label, if it has one.</param>
public sealed record AlertSubject(string Kind, long Id, string Identifier, string? Name);

/// <summary>One abnormal episode (AC-013.1).</summary>
public sealed record AlertResponse(
    long Id,
    string Type,
    string Status,
    DateTime RaisedAt,
    DateTime? AcknowledgedAt,
    DateTime? ResolvedAt,
    AlertSubject Subject);

/// <param name="Items">Newest first.</param>
/// <param name="Page">From 1.</param>
/// <param name="PageSize">How many a page holds.</param>
/// <param name="TotalCount">How many match the filters.</param>
/// <param name="TimeZone">The farm's timezone, for display.</param>
public sealed record AlertListResponse(
    IReadOnlyList<AlertResponse> Items, int Page, int PageSize, int TotalCount, string TimeZone);

public sealed class ListAlertsHandler(PastureTrackDbContext context)
{
    public async Task<AlertListResponse> HandleAsync(AlertQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        // The count and the page describe the same data.
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);
        var timeZone = await context.Farms.Select(f => f.TimeZoneId).FirstOrDefaultAsync(cancellationToken) ?? "UTC";

        var alerts = context.Alerts.AsQueryable();
        if (query.Type is { } type)
        {
            alerts = alerts.Where(a => a.Type == type);
        }

        alerts = query.Status switch
        {
            AlertStatusFilter.Open => alerts.Where(a => a.ResolvedAt == null && a.AcknowledgedAt == null),
            AlertStatusFilter.Acknowledged => alerts.Where(a => a.ResolvedAt == null && a.AcknowledgedAt != null),
            AlertStatusFilter.Resolved => alerts.Where(a => a.ResolvedAt != null),
            AlertStatusFilter.Active => alerts.Where(a => a.ResolvedAt == null),
            _ => alerts,
        };

        var total = await alerts.CountAsync(cancellationToken);
        var page = alerts.OrderByDescending(a => a.RaisedAt).ThenByDescending(a => a.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize);
        var items = await context.DescribeAsync(page, cancellationToken);
        return new AlertListResponse(items, query.Page, query.PageSize, total, timeZone);
    }
}

internal static class AlertDescriptions
{
    /// <summary>The alerts with their subjects, in one query, newest first.</summary>
    public static async Task<List<AlertResponse>> DescribeAsync(
        this PastureTrackDbContext context, IQueryable<Alert> alerts, CancellationToken cancellationToken)
    {
        var rows = await (
            from alert in alerts
            join animal in context.Livestock on alert.LivestockId equals (long?)animal.Id into animals
            from animal in animals.DefaultIfEmpty()
            join device in context.Devices on alert.DeviceId equals (long?)device.Id into devices
            from device in devices.DefaultIfEmpty()
            orderby alert.RaisedAt descending, alert.Id descending
            select new
            {
                alert.Id,
                alert.Type,
                alert.RaisedAt,
                alert.AcknowledgedAt,
                alert.ResolvedAt,
                alert.LivestockId,
                alert.DeviceId,
                AnimalIdentifier = animal.Identifier,
                AnimalName = animal.Name,
                device.DeviceIdentifier,
                device.Label,
            }).AsNoTracking().ToListAsync(cancellationToken);

        return [.. rows.Select(r => new AlertResponse(
            r.Id,
            r.Type.ToString(),
            (r.ResolvedAt is not null ? AlertStatus.Resolved
                : r.AcknowledgedAt is not null ? AlertStatus.Acknowledged
                : AlertStatus.Open).ToString(),
            r.RaisedAt,
            r.AcknowledgedAt,
            r.ResolvedAt,
            r.LivestockId is { } livestockId
                ? new AlertSubject("Livestock", livestockId, r.AnimalIdentifier, r.AnimalName)
                : new AlertSubject("Device", r.DeviceId!.Value, r.DeviceIdentifier, r.Label)))];
    }
}
