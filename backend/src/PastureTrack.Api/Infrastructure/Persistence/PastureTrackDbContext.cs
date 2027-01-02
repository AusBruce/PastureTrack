using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PastureTrack.Api.Infrastructure.Live;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence;

public sealed class PastureTrackDbContext(DbContextOptions<PastureTrackDbContext> options) : DbContext(options)
{
    public DbSet<Farm> Farms => Set<Farm>();

    public DbSet<Livestock> Livestock => Set<Livestock>();

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<Paddock> Paddocks => Set<Paddock>();

    public DbSet<DeviceAssignment> DeviceAssignments => Set<DeviceAssignment>();

    public DbSet<PaddockAssignment> PaddockAssignments => Set<PaddockAssignment>();

    public DbSet<Telemetry> Telemetry => Set<Telemetry>();

    public DbSet<Alert> Alerts => Set<Alert>();

    /// <summary>What has been saved through this context that a live view might show.</summary>
    public LiveChanges Changes { get; } = new();

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        Changes.Gather(ChangeTracker);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    /// <summary><see cref="SearchText.Fold"/>, run inside a query.</summary>
    [DbFunction(SearchText.FunctionName, IsBuiltIn = true)]
    public static string? Fold(string? text) => throw new NotSupportedException("Only for use in queries.");

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PastureTrackDbContext).Assembly);
}

/// <summary>Stores UTC and reads it back as UTC; anything else is refused (BR-012).</summary>
internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => RequireUtc(value),
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
{
    private static DateTime RequireUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc
            ? value
            : throw new InvalidOperationException("Only UTC times can be stored.");
}
