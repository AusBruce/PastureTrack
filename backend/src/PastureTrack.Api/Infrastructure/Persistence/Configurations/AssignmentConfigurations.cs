using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence.Configurations;

internal sealed class DeviceAssignmentConfiguration : IEntityTypeConfiguration<DeviceAssignment>
{
    public void Configure(EntityTypeBuilder<DeviceAssignment> builder)
    {
        builder.ToTable("DeviceAssignments", table =>
            table.HasCheckConstraint("CK_DeviceAssignments_Period", "\"EndedAt\" IS NULL OR \"EndedAt\" > \"StartedAt\""));
        builder.HasOne<Device>().WithMany().HasForeignKey(a => a.DeviceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Livestock>().WithMany().HasForeignKey(a => a.LivestockId).OnDelete(DeleteBehavior.Restrict);

        // BR-003 and BR-004: one active row per animal and per collar; history is unrestricted.
        builder.HasIndex(a => a.LivestockId, "IX_DeviceAssignments_ActiveLivestock")
            .IsUnique().HasFilter("\"EndedAt\" IS NULL");
        builder.HasIndex(a => a.DeviceId, "IX_DeviceAssignments_ActiveDevice")
            .IsUnique().HasFilter("\"EndedAt\" IS NULL");
        builder.HasIndex(a => new { a.LivestockId, a.StartedAt });
        builder.HasIndex(a => new { a.DeviceId, a.StartedAt });
    }
}

internal sealed class PaddockAssignmentConfiguration : IEntityTypeConfiguration<PaddockAssignment>
{
    public void Configure(EntityTypeBuilder<PaddockAssignment> builder)
    {
        builder.ToTable("PaddockAssignments", table =>
            table.HasCheckConstraint("CK_PaddockAssignments_Period", "\"EndedAt\" IS NULL OR \"EndedAt\" > \"StartedAt\""));
        builder.HasOne<Paddock>().WithMany().HasForeignKey(a => a.PaddockId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Livestock>().WithMany().HasForeignKey(a => a.LivestockId).OnDelete(DeleteBehavior.Restrict);

        // BR-005
        builder.HasIndex(a => a.LivestockId, "IX_PaddockAssignments_ActiveLivestock")
            .IsUnique().HasFilter("\"EndedAt\" IS NULL");
        builder.HasIndex(a => new { a.LivestockId, a.StartedAt });
        builder.HasIndex(a => a.PaddockId);
    }
}
