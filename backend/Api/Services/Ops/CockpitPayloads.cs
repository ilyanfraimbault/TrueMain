using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops;

/// <summary>
/// The admin cockpit's warm payloads: each read through its <see cref="WarmCachedRead{T}"/> and kept
/// warm by the <see cref="CockpitCacheRefresher"/>. None takes a parameter, so one key covers every
/// caller. Static so concurrent requests, each with its own scoped reader, and the refresher share
/// one pass. Every payload carries its own computed-at time, and nothing it reports moves faster
/// than the pipeline cadences behind it.
/// </summary>
internal static class CockpitPayloads
{
    /// <summary>
    /// The cockpit's one call. Every open Health page and Overview strip re-asks it on a short refresh,
    /// and a full evaluation is several grouped scans, so uncached refreshes would queue scan behind
    /// scan on a busy Postgres. The TTL matches the refresh period; a failed evaluation is not re-run
    /// for one tick.
    /// </summary>
    public static readonly WarmPayload<PipelineHealthReadModel> PipelineHealth =
        new("ops:pipeline-health", TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

    /// <summary>The Overview's counters, asked on every visit and every manual refresh.</summary>
    public static readonly WarmPayload<OverviewReadModel> Overview =
        new("ops:stats-overview", TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(30));

    /// <summary>
    /// The patch coverage: grouped scans over the fold tables, which run on an hours cadence. Each
    /// measurement degrades to <c>unknown</c> on its own, so a failure that reaches the backoff is one of
    /// the patch lists the whole page rests on.
    /// </summary>
    public static readonly WarmPayload<PatchCoverageReadModel> PatchCoverage =
        new("ops:patch-coverage", TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(30));

    /// <summary>
    /// The data-quality detector suite. The per-champion freshness breakdown is not one of these:
    /// it is the explicit, heavier click the panel offers, wanted as of that click.
    /// </summary>
    public static readonly WarmPayload<DataQualityDetectorsReadModel> DataQualityDetectors =
        new("ops:data-quality-detectors", TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30));

    /// <summary>The Aggregation panel, behind the aggregate lane's 20-minute cadence.</summary>
    public static readonly WarmPayload<AggregationsReadModel> AggregationStats =
        new("ops:aggregation-stats", TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(30));
}
