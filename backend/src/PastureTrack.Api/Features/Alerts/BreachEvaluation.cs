using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Alerts;

/// <summary>
/// The paddock each of some animals is expected in, with one fence per paddock however many animals
/// share it. Good for the transaction that read it and no longer.
/// </summary>
internal sealed class ExpectedPaddocks
{
    private readonly Dictionary<long, PaddockFence?> _byAnimal;

    private ExpectedPaddocks(Dictionary<long, PaddockFence?> byAnimal) => _byAnimal = byAnimal;

    public static async Task<ExpectedPaddocks> ReadAsync(
        PastureTrackDbContext context, IReadOnlyCollection<long> animals, CancellationToken cancellationToken)
    {
        var placed = await context.PaddockAssignments.AsNoTracking()
            .Where(a => a.EndedAt == null && animals.Contains(a.LivestockId))
            .Select(a => new { a.LivestockId, a.PaddockId })
            .ToListAsync(cancellationToken);
        var ids = placed.Select(p => p.PaddockId).Distinct().ToList();
        var fences = (await context.Paddocks.AsNoTracking()
                .Where(p => ids.Contains(p.Id) && p.RetiredAt == null)
                .Select(p => new { p.Id, p.BoundaryJson })
                .ToListAsync(cancellationToken))
            .ToDictionary(p => p.Id, p => FenceOf(p.BoundaryJson));
        return new ExpectedPaddocks(placed.ToDictionary(p => p.LivestockId, p => fences.GetValueOrDefault(p.PaddockId)));

        static PaddockFence? FenceOf(string json) =>
            Paddock.TryReadBoundary(json) is { } boundary ? new PaddockFence(boundary) : null;
    }

    /// <summary>BR-008, for a position that says where the animal is now, or null if none does.</summary>
    public bool? Breaching(long animal, GeoCoordinate? current) =>
        AlertRules.Breaching(
            _byAnimal.TryGetValue(animal, out var fence), fence, current);
}

/// <summary>
/// Judges animals again because what is expected of them changed: a boundary was redrawn or they were
/// moved (AC-008.6, AC-009.5). Only a stored position that is still current counts; nothing is made up
/// and no animal is moved.
/// </summary>
internal static class BreachEvaluation
{
    public static async Task ReevaluateAsync(
        PastureTrackDbContext context,
        IReadOnlyCollection<long> animals,
        DateTime now,
        TimeSpan freshness,
        CancellationToken cancellationToken)
    {
        if (animals.Count == 0)
        {
            return;
        }

        var offlineMinutes = await context.Farms.Select(f => (int?)f.OfflineMinutes)
            .SingleOrDefaultAsync(cancellationToken) ?? Farm.DefaultOfflineMinutes;
        var cutoff = ConnectivityPolicy.Cutoff(now, offlineMinutes);
        var expected = await ExpectedPaddocks.ReadAsync(context, animals, cancellationToken);
        var held = await (
            from a in context.Livestock.Where(l => l.ArchivedAt == null && animals.Contains(l.Id))
            join worn in context.DeviceAssignments.Where(x => x.EndedAt == null)
                on a.Id equals worn.LivestockId into current
            from worn in current.DefaultIfEmpty()
            join device in context.Devices on worn.DeviceId equals device.Id into devices
            from device in devices.DefaultIfEmpty()
            select new
            {
                a.Id,
                a.LastLatitude,
                a.LastLongitude,
                a.LastLocationRecordedAt,
                a.LocationStale,
                AssignedAt = (DateTime?)worn.StartedAt,
                device.LastReceivedAt,
            }).AsNoTracking().ToListAsync(cancellationToken);

        var ledger = await AlertLedger.OpenAsync(context, animals, [], cancellationToken);
        foreach (var animal in held)
        {
            GeoCoordinate? position = null;
            if (animal is { LastLatitude: { } latitude, LastLongitude: { } longitude, LastLocationRecordedAt: { } recordedAt }
                && !LocationPolicy.IsStale(
                    animal.LocationStale,
                    animal.AssignedAt is null
                        ? null
                        : ConnectivityPolicy.StatusOf(animal.LastReceivedAt, animal.AssignedAt, cutoff),
                    recordedAt, animal.AssignedAt, now, freshness))
            {
                position = new GeoCoordinate(latitude, longitude);
            }

            ledger.Judge(AlertType.BoundaryBreach, animal.Id, expected.Breaching(animal.Id, position), now);
        }

        await ledger.SaveAsync(cancellationToken);
    }
}
