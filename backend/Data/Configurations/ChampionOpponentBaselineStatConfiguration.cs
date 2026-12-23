using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionOpponentBaselineStatConfiguration : IEntityTypeConfiguration<ChampionOpponentBaselineStat>
{
    public void Configure(EntityTypeBuilder<ChampionOpponentBaselineStat> entity)
    {
        entity.ToTable("champion_opponent_baseline_stats");

        entity.Property(e => e.TeamPosition).IsLane();
        entity.Property(e => e.Side).HasMaxLength(8);
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.EloBracket).IsEloBracket();

        entity.HasIndex(e => new { e.ChampionId, e.TeamPosition, e.Side, e.Patch, e.EloBracket })
            .IsUnique()
            .HasDatabaseName("IX_champion_opponent_baseline_stats_grain");
    }
}
