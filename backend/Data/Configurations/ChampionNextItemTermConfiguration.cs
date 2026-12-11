using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

/// <summary>
/// The next-item model's terms (#1749), derived from the item-context counters like the
/// verdicts and stored the same way: enum columns as text, one range per served scope.
/// </summary>
public sealed class ChampionNextItemTermConfiguration : IEntityTypeConfiguration<ChampionNextItemTerm>
{
    public void Configure(EntityTypeBuilder<ChampionNextItemTerm> entity)
    {
        entity.ToTable("champion_next_item_terms");

        entity.Property(e => e.Position).IsLane();
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.Slot).HasConversion<string>().HasMaxLength(16);
        entity.Property(e => e.Axis).HasConversion<string>().HasMaxLength(32);
        entity.Property(e => e.Bucket).HasConversion<string>().HasMaxLength(8);
        entity.Property(e => e.PatchWindow).HasDefaultValue(1);

        // The read loads one champion's whole model at one position on one patch, so the
        // grain leads with exactly those three and the model is one range scan.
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
        }).IsUnique().HasDatabaseName("IX_champion_next_item_terms_grain");
    }
}
