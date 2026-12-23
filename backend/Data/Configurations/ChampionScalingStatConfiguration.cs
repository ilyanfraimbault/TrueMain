using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionScalingStatConfiguration : IEntityTypeConfiguration<ChampionScalingStat>
{
    public void Configure(EntityTypeBuilder<ChampionScalingStat> entity)
    {
        entity.ToTable("champion_scaling_stats");

        entity.Property(e => e.TeamPosition).IsLane();
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.EloBracket).IsEloBracket();

        // The aggregate grain, the upsert's ON CONFLICT target, and the scaling read's
        // seek at once: one champion at one lane, then its patch and bands.
        entity.HasIndex(e => new
        {
            e.ChampionId,
            e.TeamPosition,
            e.Patch,
            e.EloBracket,
            e.Bucket,
        }).IsUnique().HasDatabaseName("IX_champion_scaling_stats_grain");
    }
}
