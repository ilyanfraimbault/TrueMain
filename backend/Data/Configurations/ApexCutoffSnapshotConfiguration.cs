using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ApexCutoffSnapshotConfiguration : IEntityTypeConfiguration<ApexCutoffSnapshot>
{
    public void Configure(EntityTypeBuilder<ApexCutoffSnapshot> entity)
    {
        entity.ToTable("apex_cutoff_snapshots");

        entity.HasKey(e => new { e.PlatformId, e.Tier, e.CapturedOnUtc });

        entity.Property(e => e.PlatformId)
            .HasMaxLength(8);

        entity.Property(e => e.Tier)
            .HasMaxLength(16)
            .HasConversion<RankTierConverter>();

        entity.Property(e => e.IsEstimated)
            .HasDefaultValue(false);
    }
}
