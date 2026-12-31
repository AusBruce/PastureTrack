using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Devices;

/// <summary>Pages every collar by identifier, entirely in SQL.</summary>
public sealed class ListDevicesHandler(PastureTrackDbContext context, TimeProvider clock)
{
    public async Task<DeviceListResponse> HandleAsync(DeviceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var now = clock.GetUtcNow().UtcDateTime; // read once, so that every collar is judged alike

        // The total and the page must describe the same data.
        await using var snapshot = await context.BeginReadSnapshotAsync(cancellationToken);
        var farm = await context.FarmSettingsAsync(cancellationToken);
        var cutoff = ConnectivityPolicy.Cutoff(now, farm.OfflineMinutes);
        var total = await context.Devices.CountAsync(cancellationToken);

        var rows = await context.Current(context.Devices.AsNoTracking())
            .OrderBy(r => r.NormalisedIdentifier)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(row => new DeviceListItem(
            row.Id,
            row.Identifier,
            row.Label,
            row.Wearer(),
            row.BatteryPercent,
            row.IsLow(farm.LowBatteryPercent),
            ConnectivityPolicy.StatusOf(row.LastReceivedAt, row.AssignedAt, cutoff).ToString(),
            row.LastReceivedAt)).ToList();

        return new DeviceListResponse(items, query.Page, query.PageSize, total, farm.TimeZoneId);
    }
}
