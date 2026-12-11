using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionItemContextTotalConfiguration : IEntityTypeConfiguration<ChampionItemContextTotal>
{
    public void Configure(EntityTypeBuilder<ChampionItemContextTotal> entity)
    {
        entity.ToTable("champion_item_context_totals");

        entity.Property(e => e.Position).IsLane();
        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.Slot).HasConversion<string>().HasMaxLength(16);
        entity.Property(e => e.Axis).HasConversion<string>().HasMaxLength(32);
        entity.Property(e => e.Bucket).HasConversion<string>().HasMaxLength(8);

        entity.HasIndex(e => new
        {
            e.Patch,
            e.ChampionId,
            e.Position,
            e.Slot,
            e.ParentItemId,
            e.Axis,
            e.Bucket,
        }).IsUnique().HasDatabaseName("IX_champion_item_context_totals_grain");
    }
}
