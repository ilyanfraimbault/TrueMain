using System.Collections.Frozen;

namespace TrueMain.Mcp;

/// <summary>
/// The <c>/ops</c> reads the endpoint relays. An allowlist of exact paths: the relay holds the ops
/// key, so a path the caller can shape would reach every operator route.
/// </summary>
internal static class OpsReadPolicy
{
    private static readonly FrozenSet<string> Paths = new[]
    {
        "audit-events", "candidates/funnel", "candidates/queue-latency", "candidates/stock", "configuration", "crashes",
        "data-quality/aggregate-freshness", "data-quality/detectors", "data-quality/incomplete-matches",
        "data-quality/incomplete-matches/counts", "db/history", "db/tables", "deployments", "desktop/usage",
        "health-alerts", "ingestor-metrics", "logs", "patch-coverage", "pipeline", "pipeline-health",
        "process-iterations", "process-iterations/latest", "process-runs", "process-runs/rollup", "request-latency",
        "riot-quota", "riot-usage", "stats/aggregations", "stats/champions", "stats/matches-ingested",
        "stats/matches-over-time", "stats/overview"
    }.ToFrozenSet(StringComparer.Ordinal);

    public static string Describe { get; } = string.Join(", ", Paths.Order(StringComparer.Ordinal));

    /// <summary>The relative address of an allowed read, its query string rebuilt from the parsed pairs.</summary>
    public static string Resolve(string path, string? query)
    {
        if (!Paths.Contains(path))
        {
            throw new McpQueryException($"Path not allowed. Allowed: {Describe}.");
        }

        var pairs = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query);
        return Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString($"/ops/{path}", pairs);
    }
}
