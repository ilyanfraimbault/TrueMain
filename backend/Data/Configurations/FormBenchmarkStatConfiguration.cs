using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class FormBenchmarkStatConfiguration : IEntityTypeConfiguration<FormBenchmarkStat>
{
    public void Configure(EntityTypeBuilder<FormBenchmarkStat> entity)
    {
        entity.ToTable("form_benchmark_stats");

        entity.Property(e => e.Patch).IsPatch();
        entity.Property(e => e.Tier).HasMaxLength(20).HasConversion<RankTierConverter>();
        entity.Property(e => e.Position).IsLane();
        // Text, per the enum rule (decisions/backend-conventions.md): an aggregate key read
        // in ad-hoc SQL, not an internal flow flag.
        entity.Property(e => e.Metric).HasMaxLength(24).HasConversion<string>();

        // Natural key on the grain + the ON CONFLICT target of the incremental upsert.
        // Position leads because the read is "every tier of one position over the last few
        // patches", as for the pace benchmark.
        entity.HasIndex(e => new
        {
            e.Position,
            e.Patch,
            e.Tier,
            e.Metric,
            e.Bucket,
        }).IsUnique().HasDatabaseName("IX_form_benchmark_stats_grain");
    }
}
