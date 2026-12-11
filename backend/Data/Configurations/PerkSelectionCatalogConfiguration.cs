using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class PerkSelectionCatalogConfiguration : IEntityTypeConfiguration<PerkSelectionCatalog>
{
    public void Configure(EntityTypeBuilder<PerkSelectionCatalog> entity)
    {
        entity.ToTable("perk_selection_catalog");

        entity.Property(e => e.Id)
            .ValueGeneratedOnAdd();

        entity.Property(e => e.StyleDescription)
            .HasMaxLength(16);

        entity.HasIndex(e => new { e.StyleId, e.SelectionIndex, e.PerkId, e.StyleDescription })
            .IsUnique();
    }
}
