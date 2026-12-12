using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class PaceBenchmarkStatConfiguration : IEntityTypeConfiguration<PaceBenchmarkStat>
{
    public void Configure(EntityTypeBuilder<PaceBenchmarkStat> entity)
    {
        entity.ToTable("pace_benchmark_stats");

        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.Tier).HasMaxLength(20).HasConversion<RankTierConverter>();
        entity.Property(e => e.Position).IsLane();
        // Text, per the enum rule (decisions/backend-conventions.md): an aggregate key read
        // in ad-hoc SQL, not an internal flow flag.
        entity.Property(e => e.Metric).HasMaxLength(16).HasConversion<string>();

        // Natural key on the grain + the ON CONFLICT target of the incremental upsert.
        // Position leads because the read is "every tier and minute of one position over
        // the last few patches".
        entity.HasIndex(e => new
        {
            e.Position,
            e.Patch,
            e.Tier,
            e.Minute,
            e.Metric,
            e.Bucket,
        }).IsUnique().HasDatabaseName("IX_pace_benchmark_stats_grain");
    }
}
