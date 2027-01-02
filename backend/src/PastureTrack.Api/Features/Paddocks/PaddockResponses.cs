using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Paddocks;

/// <summary>A paddock in use, as a choice or a row.</summary>
/// <param name="Id">Key of the paddock.</param>
/// <param name="Name">Its name.</param>
/// <param name="AssignedAnimals">Animals assigned to it now, wherever they were last seen.</param>
public sealed record PaddockOption(long Id, string Name, int AssignedAnimals);

public sealed record PaddockCorner(double Latitude, double Longitude);

/// <param name="Id">Key of the paddock.</param>
/// <param name="Name">Its name.</param>
/// <param name="Boundary">The stored corners in order, or null when they cannot be read.</param>
/// <param name="Version">Send this back to change or retire the paddock.</param>
/// <param name="AssignedAnimals">Animals assigned to it now.</param>
/// <param name="RetiredAt">When it was taken out of use, or null.</param>
public sealed record PaddockDetail(
    long Id,
    string Name,
    IReadOnlyList<PaddockCorner>? Boundary,
    int Version,
    int AssignedAnimals,
    DateTime? RetiredAt)
{
    internal static PaddockDetail From(Paddock paddock, int assignedAnimals) => new(
        paddock.Id,
        paddock.Name,
        Paddock.TryReadBoundary(paddock.BoundaryJson)?
            .Select(v => new PaddockCorner(v.Latitude, v.Longitude)).ToList(),
        paddock.Version,
        assignedAnimals,
        paddock.RetiredAt);
}

public static class PaddockQueries
{
    /// <summary>
    /// The open assignments of animals still on the farm: one rule for every count, and for BR-011.
    /// </summary>
    public static IQueryable<PaddockAssignment> CurrentPaddockAssignments(this PastureTrackDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.PaddockAssignments.Where(a => a.EndedAt == null
            && context.Livestock.Any(l => l.Id == a.LivestockId && l.ArchivedAt == null));
    }

    public static Task<int> AssignedToAsync(
        this PastureTrackDbContext context, long paddockId, CancellationToken cancellationToken) =>
        context.CurrentPaddockAssignments().CountAsync(a => a.PaddockId == paddockId, cancellationToken);
}
