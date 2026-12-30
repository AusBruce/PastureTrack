using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence.Configurations;

internal sealed class FarmConfiguration : IEntityTypeConfiguration<Farm>
{
    public void Configure(EntityTypeBuilder<Farm> builder)
    {
        builder.ToTable("Farms", table =>
        {
            table.HasCheckConstraint("CK_Farms_LowBatteryPercent", "\"LowBatteryPercent\" BETWEEN 0 AND 100");
            table.HasCheckConstraint("CK_Farms_OfflineMinutes", "\"OfflineMinutes\" > 0");
        });
        builder.Property(f => f.Name).HasMaxLength(Farm.NameMaxLength);
        builder.Property(f => f.TimeZoneId).HasMaxLength(Farm.NameMaxLength);
        builder.Property(f => f.DataSetId).HasMaxLength(Farm.NameMaxLength);
        builder.Property(f => f.Version).IsConcurrencyToken();
    }
}
