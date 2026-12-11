using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionItemContextVerdictConfiguration : IEntityTypeConfiguration<ChampionItemContextVerdict>
{
    public void Configure(EntityTypeBuilder<ChampionItemContextVerdict> entity)
    {
        entity.ToTable("champion_item_context_verdicts");

        entity.Property(e => e.Position).IsLane();
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.Slot).HasConversion<string>().HasMaxLength(16);
        entity.Property(e => e.Class).HasConversion<string>().HasMaxLength(16);
        entity.Property(e => e.PatchWindow).HasDefaultValue(1);

        // The findings ride as jsonb like every other structured payload in this schema
        // (match_participants.ItemEvents is the precedent): they are read as a whole, per
        // row, and never filtered on in SQL.
        entity.Property(e => e.Axes).HasColumnType("jsonb");

        // The read's access path: one champion, one position, one patch — every verdict of
        // every slot in one range scan, which is exactly what the page asks for.
        entity.HasIndex(e => new
        {
            e.Patch,
            e.ChampionId,
            e.Position,
            e.Slot,
            e.ParentItemId,
            e.ItemId,
        }).IsUnique().HasDatabaseName("IX_champion_item_context_verdicts_grain");
    }
}
