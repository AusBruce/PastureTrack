using Microsoft.EntityFrameworkCore;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Domain;

namespace PastureTrack.Api.Features.Devices;

/// <summary>What the list and the detail view both read and derive about a collar.</summary>
internal static class DeviceRows
{
    /// <summary>
    /// Each collar with the animal wearing it now. Ended assignments are left out, and the partial
    /// unique index allows one current row, so no collar appears twice.
    /// </summary>
    public static IQueryable<DeviceRow> Current(this PastureTrackDbContext context, IQueryable<Device> devices) =>
        from device in devices
        join worn in context.DeviceAssignments.Where(a => a.EndedAt == null)
            on device.Id equals worn.DeviceId into currentAssignment
        from worn in currentAssignment.DefaultIfEmpty()
        join animal in context.Livestock on worn.LivestockId equals animal.Id into animals
        from animal in animals.DefaultIfEmpty()
        select new DeviceRow
        {
            Id = device.Id,
            Identifier = device.DeviceIdentifier,
            NormalisedIdentifier = device.NormalisedIdentifier,
            Label = device.Label,
            Version = device.Version,
            BatteryPercent = device.LastBatteryPercent,
            LastReceivedAt = device.LastReceivedAt,
            Latitude = device.LastLatitude,
            Longitude = device.LastLongitude,
            RecordedAt = device.LastRecordedAt,
            AssignedAt = (DateTime?)worn.StartedAt,
            AssignmentId = (long?)worn.Id,
            AnimalId = (long?)animal.Id,
            AnimalIdentifier = animal.Identifier,
            AnimalName = animal.Name,
        };

    public static async Task<FarmSettings> FarmSettingsAsync(
        this PastureTrackDbContext context, CancellationToken cancellationToken) =>
        await context.Farms
            .Select(f => new FarmSettings(f.LowBatteryPercent, f.OfflineMinutes, f.TimeZoneId))
            .SingleOrDefaultAsync(cancellationToken)
        ?? new FarmSettings(Farm.DefaultLowBatteryPercent, Farm.DefaultOfflineMinutes, "UTC");

    public static DeviceWearer? Wearer(this DeviceRow row) =>
        row.AnimalId is { } id ? new DeviceWearer(id, row.AnimalIdentifier!, row.AnimalName) : null;

    /// <summary>BR-006: an unknown level is not low.</summary>
    public static bool IsLow(this DeviceRow row, int thresholdPercent) =>
        row.BatteryPercent is { } level && BatteryPolicy.IsLow(level, thresholdPercent);
}

internal sealed class DeviceRow
{
    public long Id { get; init; }

    public required string Identifier { get; init; }

    public required string NormalisedIdentifier { get; init; }

    public string? Label { get; init; }

    public int Version { get; init; }

    public double? BatteryPercent { get; init; }

    public DateTime? LastReceivedAt { get; init; }

    public double? Latitude { get; init; }

    public double? Longitude { get; init; }

    public DateTime? RecordedAt { get; init; }

    public DateTime? AssignedAt { get; init; }

    public long? AssignmentId { get; init; }

    public long? AnimalId { get; init; }

    public string? AnimalIdentifier { get; init; }

    public string? AnimalName { get; init; }
}

/// <summary>The farm's settings, or the defaults for a database that has no farm yet.</summary>
internal sealed record FarmSettings(int LowBatteryPercent, int OfflineMinutes, string TimeZoneId);
