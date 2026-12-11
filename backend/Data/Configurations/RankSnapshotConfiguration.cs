using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class RankSnapshotConfiguration : IEntityTypeConfiguration<RankSnapshot>
{
    public void Configure(EntityTypeBuilder<RankSnapshot> entity)
    {
        entity.ToTable("rank_snapshots");

        entity.Property(e => e.Id)
            .ValueGeneratedOnAdd();

        entity.Property(e => e.CapturedAtUtc)
            .HasDefaultValueSql("now()");

        entity.Property(e => e.Tier)
            .HasMaxLength(16)
            .HasConversion<RankTierConverter>();

        entity.Property(e => e.Division)
            .HasMaxLength(4)
            .HasConversion<RankDivisionConverter>();

        entity.HasOne(e => e.RiotAccount)
            .WithMany()
            .HasForeignKey(e => e.RiotAccountId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasIndex(e => new { e.RiotAccountId, e.CapturedAtUtc })
            .HasDatabaseName("IX_rank_snapshots_account_captured")
            .IsDescending(false, true);
    }
}
