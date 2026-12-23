using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class BanScopeTotalConfiguration : IEntityTypeConfiguration<BanScopeTotal>
{
    public void Configure(EntityTypeBuilder<BanScopeTotal> entity)
    {
        entity.ToTable("ban_scope_totals");

        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.EloBracket).IsLegacyEloBracket().HasDefaultValue(string.Empty);

        // Natural key on the grain + the ON CONFLICT target of the incremental
        // upsert. One row per (patch, band), so this doubles as the read seek.
        entity.HasIndex(e => new
        {
            e.Patch,
            e.EloBracket,
        }).IsUnique().HasDatabaseName("IX_ban_scope_totals_grain");
    }
}
