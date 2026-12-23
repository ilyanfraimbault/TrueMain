using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionOpponentStatConfiguration : IEntityTypeConfiguration<ChampionOpponentStat>
{
    public void Configure(EntityTypeBuilder<ChampionOpponentStat> entity)
    {
        entity.ToTable("champion_opponent_stats");

        entity.Property(e => e.TeamPosition).IsLane();
        entity.Property(e => e.OpponentPosition).IsLane();
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.EloBracket).IsEloBracket();

        // The aggregate grain, the upsert's ON CONFLICT target, and the draft read's
        // seek at once: candidates at our lane, against the enemies on the board.
        entity.HasIndex(e => new
        {
            e.ChampionId,
            e.TeamPosition,
            e.OpponentChampionId,
            e.OpponentPosition,
            e.Patch,
            e.EloBracket,
        }).IsUnique().HasDatabaseName("IX_champion_opponent_stats_grain");
    }
}
