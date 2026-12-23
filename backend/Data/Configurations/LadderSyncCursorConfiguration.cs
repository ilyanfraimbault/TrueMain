using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class LadderSyncCursorConfiguration : IEntityTypeConfiguration<LadderSyncCursor>
{
    public void Configure(EntityTypeBuilder<LadderSyncCursor> entity)
    {
        entity.ToTable("ladder_sync_cursors");

        entity.HasKey(e => e.PlatformId);

        entity.Property(e => e.PlatformId)
            .HasMaxLength(8);

        entity.Property(e => e.Tier)
            .HasMaxLength(16)
            .HasConversion<RankTierConverter>();

        entity.Property(e => e.Division)
            .HasMaxLength(4)
            .HasConversion<RankDivisionConverter>();

        entity.Property(e => e.UpdatedAtUtc)
            .ValueGeneratedOnAdd()
            .HasDefaultValueSql("now()");
    }
}
