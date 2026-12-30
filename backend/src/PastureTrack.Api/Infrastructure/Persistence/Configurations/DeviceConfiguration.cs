using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence.Configurations;

internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("Devices", table =>
        {
            table.HasCheckConstraint("CK_Devices_Identifier", "\"NormalisedIdentifier\" <> ''");
            table.HasCheckConstraint("CK_Devices_Battery", "\"LastBatteryPercent\" BETWEEN 0 AND 100");
        });
        builder.HasOne<Farm>().WithMany().HasForeignKey(d => d.FarmId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(d => d.DeviceIdentifier).HasMaxLength(BusinessIdentifier.MaxLength);
        builder.Property(d => d.NormalisedIdentifier).HasMaxLength(BusinessIdentifier.MaxLength);
        builder.Property(d => d.Label).HasMaxLength(Device.LabelMaxLength);
        builder.Property(d => d.Version).IsConcurrencyToken();

        // BR-002
        builder.HasIndex(d => d.NormalisedIdentifier).IsUnique();
    }
}
