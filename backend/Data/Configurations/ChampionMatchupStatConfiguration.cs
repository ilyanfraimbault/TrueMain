using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionMatchupStatConfiguration : IEntityTypeConfiguration<ChampionMatchupStat>
{
    public void Configure(EntityTypeBuilder<ChampionMatchupStat> entity)
    {
        entity.ToTable("champion_matchup_stats");

        entity.Property(e => e.TeamPosition).IsLane();
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.EloBracket).IsLegacyEloBracket().HasDefaultValue(string.Empty);
        entity.Property(e => e.LaneGames).HasDefaultValue(0);
        entity.Property(e => e.LaneWins).HasDefaultValue(0);
        entity.Property(e => e.LaneLosses).HasDefaultValue(0);
        entity.Property(e => e.LaneGoldDiffSum).HasDefaultValue(0L);
        entity.Property(e => e.LaneGoldDiffGames).HasDefaultValue(0);
        entity.Property(e => e.LaneXpDiffSum).HasDefaultValue(0L);
        entity.Property(e => e.LaneXpDiffGames).HasDefaultValue(0);

        // Natural key on the aggregate grain (now split per elo band). Its leading
        // (ChampionId, TeamPosition) prefix is still the read seek: the matchups
        // read filters on those two, optionally narrows to a set of bands, then
        // folds opponents to the requested patch scope.
        entity.HasIndex(e => new { e.ChampionId, e.TeamPosition, e.OpponentChampionId, e.Patch, e.EloBracket })
            .IsUnique();
    }
}
