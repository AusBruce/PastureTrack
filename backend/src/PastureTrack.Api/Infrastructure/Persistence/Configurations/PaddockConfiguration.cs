using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PastureTrack.Domain;

namespace PastureTrack.Api.Infrastructure.Persistence.Configurations;

internal sealed class PaddockConfiguration : IEntityTypeConfiguration<Paddock>
{
    public void Configure(EntityTypeBuilder<Paddock> builder)
    {
        builder.ToTable("Paddocks");
        builder.HasOne<Farm>().WithMany().HasForeignKey(p => p.FarmId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Name).HasMaxLength(Paddock.NameMaxLength).UseCollation("NOCASE");
        builder.Property(p => p.Version).IsConcurrencyToken();
        builder.HasIndex(p => new { p.FarmId, p.Name }).IsUnique();
    }
}
