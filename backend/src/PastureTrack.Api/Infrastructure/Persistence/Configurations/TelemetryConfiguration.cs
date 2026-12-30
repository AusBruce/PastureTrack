using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence.Configurations;

internal sealed class TelemetryConfiguration : IEntityTypeConfiguration<Telemetry>
{
    public void Configure(EntityTypeBuilder<Telemetry> builder)
    {
        builder.ToTable("Telemetry", table =>
        {
            table.HasCheckConstraint("CK_Telemetry_Position",
                "\"Latitude\" BETWEEN -90 AND 90 AND \"Longitude\" BETWEEN -180 AND 180");
            table.HasCheckConstraint("CK_Telemetry_Battery", "\"BatteryPercent\" BETWEEN 0 AND 100");
        });
        builder.HasOne<Device>().WithMany().HasForeignKey(t => t.DeviceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Livestock>().WithMany().HasForeignKey(t => t.LivestockId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => new { t.DeviceId, t.RecordedAt }).IsUnique();
        builder.HasIndex(t => new { t.LivestockId, t.RecordedAt });
    }
}
