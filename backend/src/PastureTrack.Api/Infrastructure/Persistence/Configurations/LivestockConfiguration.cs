using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence.Configurations;

internal sealed class LivestockConfiguration : IEntityTypeConfiguration<Livestock>
{
    public void Configure(EntityTypeBuilder<Livestock> builder)
    {
        builder.ToTable("Livestock", table =>
        {
            // Q15: the allowed types are a fixed list.
            table.HasCheckConstraint("CK_Livestock_Type", "\"Type\" IN ('Cattle', 'Sheep')");
            table.HasCheckConstraint("CK_Livestock_Identifier", "\"NormalisedIdentifier\" <> ''");
            table.HasCheckConstraint("CK_Livestock_Position",
                "\"LastLatitude\" BETWEEN -90 AND 90 AND \"LastLongitude\" BETWEEN -180 AND 180");
        });
        builder.HasOne<Farm>().WithMany().HasForeignKey(l => l.FarmId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(l => l.Identifier).HasMaxLength(BusinessIdentifier.MaxLength);
        builder.Property(l => l.NormalisedIdentifier).HasMaxLength(BusinessIdentifier.MaxLength);
        builder.Property(l => l.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Name).HasMaxLength(PastureTrack.Domain.Livestock.NameMaxLength);
        builder.Property(l => l.Version).IsConcurrencyToken();

        // BR-001: unique across all animals, archived ones included.
        builder.HasIndex(l => l.NormalisedIdentifier).IsUnique();
    }
}
