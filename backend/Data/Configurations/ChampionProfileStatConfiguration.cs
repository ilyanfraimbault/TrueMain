using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionProfileStatConfiguration : IEntityTypeConfiguration<ChampionProfileStat>
{
    public void Configure(EntityTypeBuilder<ChampionProfileStat> entity)
    {
        entity.ToTable("champion_profile_stats");

        entity.Property(e => e.Position).IsLane();
        entity.Property(e => e.Patch).IsPatch();

        entity.Property(e => e.IsRanged).IsRequired(false);

        // Natural key on the grain + the ON CONFLICT target of the incremental upsert.
        // Patch leads because the situational fold (#1450) reads every champion's
        // profile for one patch to qualify a draft — one range scan rather than a seek
        // per co-participant.
        entity.HasIndex(e => new
        {
            e.Patch,
            e.ChampionId,
            e.Position,
        }).IsUnique().HasDatabaseName("IX_champion_profile_stats_grain");
    }
}
