using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Movements;

/// <summary>One animal's accepted readings in a range, oldest first, a page at a time.</summary>
/// <param name="Subject">Whose movements these are, archived or not.</param>
/// <param name="TimeZone">The farm's IANA timezone.</param>
/// <param name="From">Start of the range, UTC.</param>
/// <param name="To">End of the range, UTC.</param>
/// <param name="FromLocal">Start as the farm's clock shows it.</param>
/// <param name="ToLocal">End as the farm's clock shows it.</param>
/// <param name="GapMinutes">A longer silence than this breaks a track (proposed, Q3).</param>
/// <param name="Page"></param>
/// <param name="PageSize"></param>
/// <param name="TotalCount">Every reading in the range, across all pages.</param>
/// <param name="Points"></param>
public sealed record MovementHistoryResponse(
    MovementSubject Subject,
    string TimeZone,
    DateTime From,
    DateTime To,
    string FromLocal,
    string ToLocal,
    int GapMinutes,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<MovementPoint> Points);

public sealed record MovementSubject(
    long Id, string Identifier, string? Name, LivestockType Type, DateTime? ArchivedAt);

/// <param name="Latitude">WGS 84.</param>
/// <param name="Longitude">WGS 84.</param>
/// <param name="RecordedAt">When the collar recorded the position.</param>
/// <param name="DeviceId">The collar that recorded it.</param>
/// <param name="DeviceIdentifier">Its ID.</param>
/// <param name="Break">
/// Why no line should join this point to the one before it: "Gap" for a silence, "CollarChange" for a
/// different assignment, or null when they join.
/// </param>
public sealed record MovementPoint(
    double Latitude, double Longitude, DateTime RecordedAt, long DeviceId, string DeviceIdentifier, string? Break);

public static class MovementEndpoints
{
    /// <summary>A month of farm-clock time.</summary>
    public const int MaxRangeDays = 31;

    /// <summary>A day of readings every 30 seconds fits one page.</summary>
    public const int MaxPageSize = 5000;

    public static IServiceCollection AddMovements(this IServiceCollection services) =>
        services.AddScoped<GetMovementHistoryHandler>();

    public static IEndpointRouteBuilder MapMovements(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/v1/livestock/{id:long}/movements",
                async Task<Results<Ok<MovementHistoryResponse>, ValidationProblem, ProblemHttpResult>> (
                    long id, string? from, string? to, string? page, string? pageSize,
                    GetMovementHistoryHandler handler, CancellationToken cancellationToken) =>
                {
                    var errors = new Dictionary<string, string[]>();
                    var query = await handler.ReadQueryAsync(from, to, page, pageSize, errors, cancellationToken);
                    if (query is null)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    return await handler.HandleAsync(id, query, cancellationToken) is { } history
                        ? TypedResults.Ok(history)
                        : TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            type: ProblemTypes.LivestockNotFound,
                            title: "There is no such animal");
                })
            .WithTags("Livestock")
            .WithName("GetLivestockMovements")
            .WithSummary("An animal's recorded positions in a farm-local range")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);
        return routes;
    }
}

/// <param name="Zone">The farm's timezone.</param>
/// <param name="From">Included.</param>
/// <param name="To">The end asked for.</param>
/// <param name="Before">Excluded: the end plus the precision it was given to.</param>
/// <param name="Page"></param>
/// <param name="PageSize"></param>
public sealed record MovementQuery(
    TimeZoneInfo Zone, DateTime From, DateTime To, DateTime Before, int Page, int PageSize);

public sealed class GetMovementHistoryHandler(
    PastureTrackDbContext context, TimeProvider clock, IOptions<MonitoringSettings> settings)
{
    /// <summary>
    /// Null with errors added when the request cannot be understood. Without either end the range is
    /// the 24 hours up to now; with one, the other is 24 hours away from it.
    /// </summary>
    public async Task<MovementQuery?> ReadQueryAsync(
        string? from, string? to, string? page, string? pageSize,
        Dictionary<string, string[]> errors, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var start = Bound("from", from);
        var end = Bound("to", to);
        var pageNumber = QueryValues.Number("page", page, int.MaxValue / MovementEndpoints.MaxPageSize, errors) ?? 1;
        var size = QueryValues.Number("pageSize", pageSize, MovementEndpoints.MaxPageSize, errors)
            ?? MovementEndpoints.MaxPageSize;
        if (errors.Count > 0)
        {
            return null;
        }

        // The clock decides the zone, so a farm has to exist before a local time means anything.
        var zoneId = await context.Farms.Select(f => f.TimeZoneId).SingleOrDefaultAsync(cancellationToken);
        var zone = zoneId is null ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var now = clock.GetUtcNow().UtcDateTime;
        var day = TimeSpan.FromDays(1);

        var toUtc = end is { } e ? Utc(e, isEnd: true)
            : start is { } s ? Utc(s, isEnd: false) + day
            : now;
        var fromUtc = start is { } b ? Utc(b, isEnd: false) : toUtc - day;
        var before = toUtc + (end?.Precision ?? TimeSpan.FromTicks(1));

        // Two farm-clock ends are compared as the clock shows them; with an instant, as instants.
        if (start is { } first && end is { } last
            && (first.IsInstant || last.IsInstant ? fromUtc > toUtc : first.Value > last.Value))
        {
            errors["to"] = ["The end of the range must not be before its start."];
            return null;
        }

        // Measured on the farm's clock, so that a month across a clock change is still a month.
        if (Clock(end, toUtc) - Clock(start, fromUtc) > TimeSpan.FromDays(MovementEndpoints.MaxRangeDays))
        {
            errors["to"] = [$"Choose at most {MovementEndpoints.MaxRangeDays} days at a time."];
            return null;
        }

        return new MovementQuery(zone, fromUtc, toUtc, before, (int)pageNumber, (int)size);

        DateTime Utc((DateTime Value, TimeSpan Precision, bool IsInstant) bound, bool isEnd) =>
            bound.IsInstant ? bound.Value : FarmLocalTime.ToUtc(bound.Value, zone, isEnd);

        DateTime Clock((DateTime Value, TimeSpan Precision, bool IsInstant)? bound, DateTime utc) =>
            bound is { IsInstant: false } local ? local.Value : TimeZoneInfo.ConvertTimeFromUtc(utc, zone);

        (DateTime Value, TimeSpan Precision, bool IsInstant)? Bound(string field, string? text)
        {
            if (QueryValues.Blank(text) is not { } value)
            {
                return null;
            }

            if (FarmLocalTime.TryParseInstant(value, out var instant))
            {
                return (instant, TimeSpan.FromTicks(1), true);
            }

            if (FarmLocalTime.TryParse(value, out var local, out var precision))
            {
                return (local, precision, false);
            }

            errors[field] = ["Use a farm-local date and time such as 2027-01-31T14:30, without an offset."];
            return null;
        }
    }

    /// <summary>Null when there is no such animal. Archived animals keep their history.</summary>
    public async Task<MovementHistoryResponse?> HandleAsync(
        long id, MovementQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);

        var subject = await context.Livestock
            .Where(l => l.Id == id)
            .Select(l => new MovementSubject(l.Id, l.Identifier, l.Name, l.Type, l.ArchivedAt))
            .SingleOrDefaultAsync(cancellationToken);
        if (subject is null)
        {
            return null;
        }

        // The animal's own readings, whichever collar sent them, never the current collar's.
        var readings = context.Telemetry
            .Where(t => t.LivestockId == id && t.RecordedAt >= query.From && t.RecordedAt < query.Before);
        var total = await readings.CountAsync(cancellationToken);

        // One row before the page as well, so that its first point knows what it follows.
        var skip = (query.Page - 1) * query.PageSize;
        var lead = skip > 0 ? 1 : 0;
        var rows = await (
            from reading in readings
                .OrderBy(t => t.RecordedAt)
                .ThenBy(t => t.Id)
                .Skip(skip - lead)
                .Take(query.PageSize + lead)
            join collar in context.Devices on reading.DeviceId equals collar.Id
            orderby reading.RecordedAt, reading.Id
            select new
            {
                reading.Latitude,
                reading.Longitude,
                reading.RecordedAt,
                reading.DeviceId,
                collar.DeviceIdentifier,
            }).ToListAsync(cancellationToken);

        var periods = await context.DeviceAssignments.AsNoTracking()
            .Where(a => a.LivestockId == id)
            .ToListAsync(cancellationToken);
        var gap = settings.Value.HistoryGap;

        var points = new List<MovementPoint>(rows.Count);
        (long Device, long? Period, DateTime At)? previous = null;
        foreach (var row in rows)
        {
            var period = periods.Find(a => a.DeviceId == row.DeviceId && a.Covers(row.RecordedAt))?.Id;
            var broken = previous is not { } before
                ? null
                : before.Device != row.DeviceId || before.Period != period
                    ? "CollarChange"
                    : row.RecordedAt - before.At > gap ? "Gap" : null;
            previous = (row.DeviceId, period, row.RecordedAt);
            points.Add(new MovementPoint(
                row.Latitude, row.Longitude, row.RecordedAt, row.DeviceId, row.DeviceIdentifier, broken));
        }

        return new MovementHistoryResponse(
            subject,
            query.Zone.Id,
            query.From,
            query.To,
            FarmLocalTime.Format(query.From, query.Zone),
            FarmLocalTime.Format(query.To, query.Zone),
            settings.Value.HistoryGapMinutes,
            query.Page,
            query.PageSize,
            total,
            lead == 1 && points.Count > 0 ? points[1..] : points);
    }
}
