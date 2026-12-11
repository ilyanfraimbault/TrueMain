using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

/// <summary>
/// The item-context triple (#1450). The four enum columns are stored as <b>text</b>, per
/// the enum rule in <c>decisions/backend-conventions.md</c>: these are exactly the columns
/// an operator reads by hand while asking why a card says what it says, and
/// <c>Axis = 'EnemyMagicDamage'</c> beats <c>"Axis" = 1</c> in every psql session that
/// will ever touch them.
/// </summary>
public sealed class ChampionItemContextStatConfiguration : IEntityTypeConfiguration<ChampionItemContextStat>
{
    public void Configure(EntityTypeBuilder<ChampionItemContextStat> entity)
    {
        entity.ToTable("champion_item_context_stats");

        entity.Property(e => e.Position).IsLane();
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.Slot).HasConversion<string>().HasMaxLength(16);
        entity.Property(e => e.Axis).HasConversion<string>().HasMaxLength(32);
        entity.Property(e => e.Bucket).HasConversion<string>().HasMaxLength(8);

        // Natural key on the grain and the ON CONFLICT target of the additive upsert.
        // Patch, champion and position lead because every consumer — the verdict builder
        // included — reads one champion's whole slice at a time, which is then one range
        // scan rather than a seek per item.
        entity.HasIndex(e => new
        {
            e.Patch,
            e.ChampionId,
            e.Position,
            e.Slot,
            e.ParentItemId,
            e.ItemId,
            e.Axis,
            e.Bucket,
        }).IsUnique().HasDatabaseName("IX_champion_item_context_stats_grain");
    }
}
