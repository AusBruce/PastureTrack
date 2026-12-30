using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Livestock;

/// <summary>Searches, filters, sorts and pages animals that are not archived, entirely in SQL.</summary>
public sealed class ListLivestockHandler(PastureTrackDbContext context, TimeProvider clock)
{
    private const string Escape = "\\";

    public async Task<LivestockListResponse> HandleAsync(LivestockQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var now = clock.GetUtcNow().UtcDateTime;

        // The total and the page must describe the same data.
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);
        var offlineMinutes = await context.Farms.Select(f => (int?)f.OfflineMinutes)
            .SingleOrDefaultAsync(cancellationToken);
        var cutoff = ConnectivityPolicy.Cutoff(now, offlineMinutes ?? Farm.DefaultOfflineMinutes);

        var rows = Matching(query, cutoff);
        var total = await rows.CountAsync(cancellationToken);

        // Missing names and paddocks come last in both directions; the identifier breaks ties.
        var ordered = (query.Sort, query.Descending) switch
        {
            (LivestockSort.Name, false) => rows.OrderBy(r => r.Name == null)
                .ThenBy(r => EF.Functions.Collate(r.Name, "NOCASE")),
            (LivestockSort.Name, true) => rows.OrderBy(r => r.Name == null)
                .ThenByDescending(r => EF.Functions.Collate(r.Name, "NOCASE")),
            (LivestockSort.Paddock, false) => rows.OrderBy(r => r.PaddockName == null).ThenBy(r => r.PaddockName),
            (LivestockSort.Paddock, true) => rows.OrderBy(r => r.PaddockName == null)
                .ThenByDescending(r => r.PaddockName),
            (_, false) => rows.OrderBy(r => r.NormalisedIdentifier),
            (_, true) => rows.OrderByDescending(r => r.NormalisedIdentifier),
        };

        var page = await ordered
            .ThenBy(r => r.NormalisedIdentifier)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(r => new
            {
                Row = r,
                Alerts = context.Alerts.Count(a => a.LivestockId == r.Id && a.ResolvedAt == null),
            })
            .ToListAsync(cancellationToken);

        var items = page.Select(x => new LivestockListItem(
            x.Row.Id,
            x.Row.Identifier,
            x.Row.Name,
            x.Row.Type.ToString(),
            x.Row.PaddockId,
            x.Row.PaddockName,
            x.Row.CollarIdentifier,
            StatusOf(x.Row, cutoff),
            x.Alerts)).ToList();

        return new LivestockListResponse(items, query.Page, query.PageSize, total);
    }

    /// <summary>
    /// Each animal with its current paddock and collar. Ended assignments are left out, and the
    /// partial unique indexes allow one current row of each, so no animal appears twice.
    /// </summary>
    private IQueryable<Row> Matching(LivestockQuery query, DateTime cutoff)
    {
        var animals = context.Livestock.AsNoTracking().Where(l => l.ArchivedAt == null);

        if (query.Search is { } search)
        {
            // SQLite's LIKE ignores case for ASCII letters only.
            var pattern = $"%{Literal(search)}%";
            animals = animals.Where(l =>
                EF.Functions.Like(l.Identifier, pattern, Escape) || EF.Functions.Like(l.Name!, pattern, Escape));
        }

        if (query.Type is { } type)
        {
            animals = animals.Where(l => l.Type == type);
        }

        if (query.AlertState is { } alertState)
        {
            var active = alertState == AlertState.Active;
            animals = animals.Where(l =>
                context.Alerts.Any(a => a.LivestockId == l.Id && a.ResolvedAt == null) == active);
        }

        var rows =
            from animal in animals
            join worn in context.DeviceAssignments.Where(a => a.EndedAt == null)
                on animal.Id equals worn.LivestockId into currentCollar
            from worn in currentCollar.DefaultIfEmpty()
            join device in context.Devices on worn.DeviceId equals device.Id into devices
            from device in devices.DefaultIfEmpty()
            join placed in context.PaddockAssignments.Where(a => a.EndedAt == null)
                on animal.Id equals placed.LivestockId into currentPaddock
            from placed in currentPaddock.DefaultIfEmpty()
            join paddock in context.Paddocks on placed.PaddockId equals paddock.Id into paddocks
            from paddock in paddocks.DefaultIfEmpty()
            select new Row
            {
                Id = animal.Id,
                Identifier = animal.Identifier,
                NormalisedIdentifier = animal.NormalisedIdentifier,
                Name = animal.Name,
                Type = animal.Type,
                PaddockId = (long?)paddock.Id,
                PaddockName = paddock.Name,
                CollarIdentifier = device.DeviceIdentifier,
                AssignedAt = (DateTime?)worn.StartedAt,
                LastReceivedAt = device.LastReceivedAt,
            };

        if (query.PaddockId is { } paddockId)
        {
            rows = rows.Where(r => r.PaddockId == paddockId);
        }

        // These predicates and StatusOf state the same rules (BR-007, A7).
        return query.CollarStatus switch
        {
            CollarStatus.Unassigned => rows.Where(r => r.CollarIdentifier == null),
            CollarStatus.Online => rows.Where(r => r.CollarIdentifier != null && r.LastReceivedAt >= cutoff),
            CollarStatus.Offline => rows.Where(r => r.CollarIdentifier != null
                && (r.LastReceivedAt < cutoff || (r.LastReceivedAt == null && r.AssignedAt < cutoff))),
            CollarStatus.AwaitingFirstSignal => rows.Where(r =>
                r.CollarIdentifier != null && r.LastReceivedAt == null && r.AssignedAt >= cutoff),
            _ => rows,
        };
    }

    private static CollarStatus StatusOf(Row row, DateTime cutoff)
    {
        if (row.CollarIdentifier is null)
        {
            return CollarStatus.Unassigned;
        }

        if (row.LastReceivedAt is { } received)
        {
            return received < cutoff ? CollarStatus.Offline : CollarStatus.Online;
        }

        return row.AssignedAt < cutoff ? CollarStatus.Offline : CollarStatus.AwaitingFirstSignal;
    }

    /// <summary>Makes the wildcard characters of LIKE match only themselves.</summary>
    private static string Literal(string text) => text
        .Replace(Escape, Escape + Escape, StringComparison.Ordinal)
        .Replace("%", Escape + "%", StringComparison.Ordinal)
        .Replace("_", Escape + "_", StringComparison.Ordinal);

    private sealed class Row
    {
        public long Id { get; init; }

        public required string Identifier { get; init; }

        public required string NormalisedIdentifier { get; init; }

        public string? Name { get; init; }

        public LivestockType Type { get; init; }

        public long? PaddockId { get; init; }

        public string? PaddockName { get; init; }

        public string? CollarIdentifier { get; init; }

        public DateTime? AssignedAt { get; init; }

        public DateTime? LastReceivedAt { get; init; }
    }
}
