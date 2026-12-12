using Core.Lol.Ranking;
using Data;
using Ingestor.Processes.Components.IncrementalFolds;

namespace Ingestor.Persistence;

public sealed class PaceBenchmarkStatRepository(TrueMainDbContext db) : IPaceBenchmarkStatRepository
{
    // Every ingesting account increments the same hot rows: they are taken in conflict-key
    // order so two transactions never lock them in opposite orders (#2448).
    private static readonly AdditiveUpsert<PaceBenchmarkCount> Upsert =
        new AdditiveUpsert<PaceBenchmarkCount>("pace_benchmark_stats")
            .Key("Position", "text", count => count.Key.Position)
            .Key("Patch", "text", count => count.Key.Patch)
            .Key("Tier", "text", count => count.Key.Tier.ToRiotName())
            .Key("Minute", "integer", count => count.Key.Minute)
            .Key("Metric", "text", count => count.Key.Metric.ToString())
            .Key("Bucket", "integer", count => count.Key.Bucket)
            .Sum("Count", "bigint", count => count.Count)
            .OrderByKey();

    /// <summary>The statement, for <c>AdditiveUpsertTests</c>.</summary>
    internal static string Sql => Upsert.Sql;

    public Task AddCountsAsync(
        IReadOnlyCollection<PaceBenchmarkCount> counts,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
        => Upsert.ExecuteAsync(db, counts, aggregatedAtUtc, ct);
}
