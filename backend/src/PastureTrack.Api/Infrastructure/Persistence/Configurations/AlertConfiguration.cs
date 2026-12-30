using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence.Configurations;

internal sealed class AlertConfiguration : IEntityTypeConfiguration<Alert>
{
    public void Configure(EntityTypeBuilder<Alert> builder)
    {
        builder.ToTable("Alerts", table => table.HasCheckConstraint("CK_Alerts_Subject",
            "(\"Type\" = 'BoundaryBreach' AND \"LivestockId\" IS NOT NULL AND \"DeviceId\" IS NULL) OR "
            + "(\"Type\" IN ('LowBattery', 'Offline') AND \"DeviceId\" IS NOT NULL AND \"LivestockId\" IS NULL)"));
        builder.HasOne<Livestock>().WithMany().HasForeignKey(a => a.LivestockId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Device>().WithMany().HasForeignKey(a => a.DeviceId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(20);

        // BR-010: two indexes, because SQLite treats nulls as distinct.
        builder.HasIndex(a => new { a.Type, a.LivestockId }, "IX_Alerts_ActiveLivestock")
            .IsUnique().HasFilter("\"ResolvedAt\" IS NULL AND \"LivestockId\" IS NOT NULL");
        builder.HasIndex(a => new { a.Type, a.DeviceId }, "IX_Alerts_ActiveDevice")
            .IsUnique().HasFilter("\"ResolvedAt\" IS NULL AND \"DeviceId\" IS NOT NULL");
        builder.HasIndex(a => a.LivestockId);
        builder.HasIndex(a => a.DeviceId);
    }
}
