using Core.Lol.Ranking;
using Data;
using Ingestor.Processes.Components.IncrementalFolds;

namespace Ingestor.Persistence;

public sealed class FormBenchmarkStatRepository(TrueMainDbContext db) : IFormBenchmarkStatRepository
{
    // Taken in conflict-key order, like the pace benchmark it is folded beside (#2448).
    private static readonly AdditiveUpsert<FormBenchmarkCount> Upsert =
        new AdditiveUpsert<FormBenchmarkCount>("form_benchmark_stats")
            .Key("Position", "text", count => count.Key.Position)
            .Key("Patch", "text", count => count.Key.Patch)
            .Key("Tier", "text", count => count.Key.Tier.ToRiotName())
            .Key("Metric", "text", count => count.Key.Metric.ToString())
            .Key("Bucket", "integer", count => count.Key.Bucket)
            .Sum("Count", "bigint", count => count.Count)
            .OrderByKey();

    /// <summary>The statement, for <c>AdditiveUpsertTests</c>.</summary>
    internal static string Sql => Upsert.Sql;

    public Task AddCountsAsync(
        IReadOnlyCollection<FormBenchmarkCount> counts,
        DateTime aggregatedAtUtc,
        CancellationToken ct)
        => Upsert.ExecuteAsync(db, counts, aggregatedAtUtc, ct);
}
