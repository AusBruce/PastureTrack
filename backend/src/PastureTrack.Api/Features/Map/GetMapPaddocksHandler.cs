using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Features.Paddocks;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Map;

/// <summary>Reads every paddock in use and counts its assigned animals in one query.</summary>
public sealed class GetMapPaddocksHandler(PastureTrackDbContext context)
{
    public async Task<List<MapPaddock>> HandleAsync(CancellationToken cancellationToken)
    {
        var assigned = context.CurrentPaddockAssignments();
        var paddocks = await context.Paddocks
            .Where(p => p.RetiredAt == null)
            .OrderBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.BoundaryJson,
                Assigned = assigned.Count(a => a.PaddockId == p.Id),
            })
            .ToListAsync(cancellationToken);

        return [.. paddocks.Select(p => new MapPaddock(
            p.Id,
            p.Name,
            Paddock.TryReadBoundary(p.BoundaryJson)?.Select(v => new MapVertex(v.Latitude, v.Longitude)).ToList(),
            p.Assigned))];
    }
}
