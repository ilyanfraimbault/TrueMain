using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class PaceSampledMatchConfiguration : IEntityTypeConfiguration<PaceSampledMatch>
{
    public void Configure(EntityTypeBuilder<PaceSampledMatch> entity)
    {
        entity.ToTable("pace_sampled_matches");

        entity.HasKey(e => e.MatchId);
        entity.Property(e => e.MatchId).HasMaxLength(64);
        entity.Property(e => e.Tier).HasMaxLength(20).HasConversion<RankTierConverter>();

        // The prune deletes by age.
        entity.HasIndex(e => e.SampledAtUtc);
    }
}
