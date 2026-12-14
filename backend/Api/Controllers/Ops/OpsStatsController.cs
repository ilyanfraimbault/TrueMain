using Microsoft.AspNetCore.Mvc;
using TrueMain.Http;
using TrueMain.ReadModels.Ops;
using TrueMain.Services;
using TrueMain.Services.Ops.Processes;
using TrueMain.Services.Ops.Stats;

namespace TrueMain.Controllers.Ops;

/// <summary>
/// The charted series under <c>/ops/stats</c>. They share the bucketing vocabulary (a granularity
/// and an optional region), hence the same parameter helpers.
/// </summary>
public sealed class OpsStatsController(
    IChampionStatsQueryService championStatsQueryService,
    MatchesOverTimeQueryService matchesOverTimeQueryService,
    MatchesIngestedQueryService matchesIngestedQueryService,
    WarmCachedRead<AggregationsReadModel> aggregationStatsQueryService,
    RiotApiUsageQueryService riotApiUsageQueryService,
    RiotQuotaQueryService riotQuotaQueryService,
    IngestorMetricsQueryService ingestorMetricsQueryService) : OpsControllerBase
{
    [HttpGet("stats/champions")]
    [ProducesResponseType(typeof(IReadOnlyList<ChampionStatRow>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ChampionStatRow>>> GetChampionStatsAsync(
        [FromQuery] string? region,
        [FromQuery] string? patch,
        [FromQuery] string? position,
        [FromQuery] int? queue,
        CancellationToken ct = default)
    {
        var rows = await championStatsQueryService.GetAsync(region, patch, position, queue, ct);
        return Ok(rows);
    }

    /// <summary>
    /// Matches-over-time histogram, bucketed by game date (<c>Match.GameStartTimeUtc</c>) at the
    /// requested <paramref name="granularity"/>, chronological. For day/week/month/year each key is
    /// the ISO-8601 UTC period start; for patch it is the normalised "MAJOR.MINOR" version, ordered by
    /// the earliest game per patch. <paramref name="region"/> is an optional <c>PlatformId</c> filter.
    /// 400 if granularity is missing or not one of day|week|month|year|patch.
    /// </summary>
    [HttpGet("stats/matches-over-time")]
    [ProducesResponseType(typeof(IReadOnlyList<MatchTimeBucket>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<MatchTimeBucket>>> GetMatchesOverTimeAsync(
        [FromQuery] string? granularity,
        [FromQuery] string? region,
        CancellationToken ct = default)
    {
        // A closed set, so the unit the query service inlines into date_trunc can only be one we own.
        if (!this.TryParseGranularity<MatchTimeGranularity>(granularity, out var parsed, out var problem))
        {
            return problem;
        }

        var rows = await matchesOverTimeQueryService.GetAsync(parsed, region, ct);
        return Ok(rows);
    }

    /// <summary>
    /// Match ingestion throughput: how many matches the pipeline ingested per period, from the
    /// recorded <c>MatchIngestion</c> run summaries.
    /// </summary>
    /// <remarks>
    /// Unlike <c>stats/matches-over-time</c>, which buckets games by when they were played, this
    /// answers whether the pipeline kept up. Bounded by the <c>process_runs</c> TTL, which the
    /// response reports.
    /// </remarks>
    [HttpGet("stats/matches-ingested")]
    [ProducesResponseType(typeof(MatchesIngestedReadModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MatchesIngestedReadModel>> GetMatchesIngestedAsync(
        [FromQuery] string? granularity,
        [FromQuery] int? windowDays,
        CancellationToken ct = default)
    {
        // Narrower than matches-over-time on purpose: patch is a property of the games, not of when we
        // ingested them, and year cannot fill two buckets under the run retention.
        if (!this.TryParseGranularity<IngestionTimeGranularity>(granularity, out var parsed, out var problem))
        {
            return problem;
        }

        var readModel = await matchesIngestedQueryService.GetAsync(parsed, windowDays, ct);
        return Ok(readModel);
    }

    /// <summary>
    /// Aggregation pipelines snapshot: per family the planner's row estimates, champion coverage and
    /// latest recorded run, plus the ingestion backlogs that read zero when caught up. Served from a
    /// short cache.
    /// </summary>
    [HttpGet("stats/aggregations")]
    [ProducesResponseType(typeof(AggregationsReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<AggregationsReadModel>> GetAggregationsAsync(CancellationToken ct = default)
    {
        var readModel = await aggregationStatsQueryService.GetAsync(ct);
        return Ok(readModel);
    }

    /// <summary>
    /// Riot API usage: call counts per endpoint, status-code breakdown, a call-volume series and the
    /// latest rate-limit header snapshot, over a relative window.
    /// </summary>
    /// <param name="window">Relative window: <c>1h</c>, <c>24h</c> (default), <c>7d</c> or <c>30d</c>.</param>
    /// <param name="endpoint">Optional exact endpoint key (e.g. <c>match-v5.match</c>) to restrict to.</param>
    /// <param name="ct">Request cancellation token.</param>
    [HttpGet("riot-usage")]
    [ProducesResponseType(typeof(RiotApiUsageReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<RiotApiUsageReadModel>> GetRiotApiUsageAsync(
        [FromQuery] string? window,
        [FromQuery] string? endpoint,
        CancellationToken ct = default)
    {
        var readModel = await riotApiUsageQueryService.GetAsync(window, endpoint, ct);
        return Ok(readModel);
    }

    /// <summary>
    /// Riot quota utilisation per routing host: each host's call rate against the app limit it
    /// advertised, its 429 rate and who spent it, plus the duty cycle of each ingestor lane.
    /// </summary>
    /// <param name="window">Relative window: <c>1h</c>, <c>24h</c> (default), <c>7d</c> or <c>30d</c>.</param>
    /// <param name="ct">Request cancellation token.</param>
    [HttpGet("riot-quota")]
    [ProducesResponseType(typeof(RiotQuotaReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<RiotQuotaReadModel>> GetRiotQuotaAsync(
        [FromQuery] string? window,
        CancellationToken ct = default)
        => Ok(await riotQuotaQueryService.GetAsync(window, ct));

    /// <summary>
    /// The Ingestor's own meter: run failures, Riot rate-limit waits and 429s, each instrument split
    /// by tag set and summed over the window.
    /// </summary>
    /// <param name="window">Relative window: <c>1h</c>, <c>24h</c> (default), <c>7d</c> or <c>30d</c>.</param>
    /// <param name="ct">Request cancellation token.</param>
    [HttpGet("ingestor-metrics")]
    [ProducesResponseType(typeof(IngestorMetricsReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<IngestorMetricsReadModel>> GetIngestorMetricsAsync(
        [FromQuery] string? window,
        CancellationToken ct = default)
        => Ok(await ingestorMetricsQueryService.GetAsync(window, ct));
}
