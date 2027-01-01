using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Map;

/// <summary>Reads every paddock and counts its assigned animals in one query.</summary>
public sealed class GetMapPaddocksHandler(PastureTrackDbContext context)
{
    public async Task<List<MapPaddock>> HandleAsync(CancellationToken cancellationToken)
    {
        var paddocks = await context.Paddocks
            .OrderBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.BoundaryJson,
                Assigned = context.PaddockAssignments.Count(a =>
                    a.PaddockId == p.Id
                    && a.EndedAt == null
                    && context.Livestock.Any(l => l.Id == a.LivestockId && l.ArchivedAt == null)),
            })
            .ToListAsync(cancellationToken);

        return [.. paddocks.Select(p => new MapPaddock(
            p.Id,
            p.Name,
            Paddock.TryReadBoundary(p.BoundaryJson)?.Select(v => new MapVertex(v.Latitude, v.Longitude)).ToList(),
            p.Assigned))];
    }
}
