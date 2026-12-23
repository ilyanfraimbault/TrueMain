using Observability.Ops;

namespace TrueMain.ReadModels.Ops;

/// <summary>
/// The operator cockpit payload: one rolled-up verdict, one line per signal, and the raw
/// measurements behind them. It composes the signals that have their own admin panels rather
/// than re-measuring them, so a tile never disagrees with the page it links to. The verdict
/// lives server-side so alerting gets the same answer.
/// </summary>
public sealed record PipelineHealthReadModel
{
    /// <summary>
    /// The worst of <see cref="Signals"/>, with precedence <c>red &gt; amber &gt; unknown &gt;
    /// green</c>: the data-quality detectors' vocabulary and precedence.
    /// </summary>
    public DetectorStatus Status { get; init; }

    /// <summary>
    /// The verdict as one sentence an operator can act on. Never blank.
    /// </summary>
    public string Headline { get; init; } = string.Empty;

    /// <summary>
    /// When these signals were measured, stated so a stale cockpit is not read as live.
    /// </summary>
    public DateTime EvaluatedAtUtc { get; init; }

    /// <summary>
    /// One line per signal, severity-ordered, each with the admin route that owns its detail.
    /// </summary>
    public IReadOnlyList<PipelineHealthSignalReadModel> Signals { get; init; } = [];

    public IReadOnlyList<ProcessHealthReadModel> Processes { get; init; } = [];

    public RawDataFreshnessReadModel RawData { get; init; } = new();

    public PipelineGapReadModel Gaps { get; init; } = new();

    /// <summary>
    /// Per-platform balance. Informational: it feeds no signal and does not move the verdict.
    /// </summary>
    public RegionBalanceReadModel RegionBalance { get; init; } = new();
}

/// <summary>
/// One cockpit signal reduced to a verdict, a sentence, and where to go for the detail.
/// </summary>
public sealed record PipelineHealthSignalReadModel
{
    /// <summary>
    /// Stable identifier: <c>processes</c>, <c>dataQuality</c>, <c>ingestionLag</c>,
    /// <c>diskForecast</c>.
    /// </summary>
    public string Key { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary><c>green</c> | <c>amber</c> | <c>red</c> | <c>unknown</c>.</summary>
    public DetectorStatus Status { get; init; }

    /// <summary>The one sentence explaining this signal's current state.</summary>
    public string Headline { get; init; } = string.Empty;

    /// <summary>
    /// Why the signal could not be measured. Set iff <see cref="Status"/> is <c>unknown</c>, so the
    /// tile never shows a healthy-looking zero.
    /// </summary>
    public string? UnknownReason { get; init; }

    /// <summary>
    /// The admin route owning this signal's depth (<c>/processes</c>,
    /// <c>/data-quality</c>, <c>/database</c>). Every tile is a link.
    /// </summary>
    public string DetailPath { get; init; } = string.Empty;
}

public sealed record ProcessHealthReadModel
{
    public string ProcessName { get; init; } = string.Empty;

    /// <summary>
    /// Effective status, PascalCase: <c>Success</c> | <c>Failed</c> | <c>Running</c> |
    /// <c>Abandoned</c> | <c>Skipped</c> | <c>Cancelled</c> | <c>Missing</c>. A <c>Running</c> row
    /// whose heartbeat has gone stale reads <c>Abandoned</c>, via the <c>ProcessRunStaleness</c>
    /// policy <c>/ops/process-runs</c> applies, so the cockpit and that panel agree.
    /// </summary>
    public ProcessRunStatus? Status { get; init; }

    /// <summary>Null when the process has never recorded a run (<c>Missing</c>).</summary>
    public DateTime? LastStartedAtUtc { get; init; }

    /// <inheritdoc cref="LastStartedAtUtc"/>
    public DateTime? LastFinishedAtUtc { get; init; }

    /// <summary>
    /// Last successful finish, all-time. Null when the process has never succeeded, which differs
    /// from "succeeded long ago".
    /// </summary>
    public DateTime? LastSuccessAtUtc { get; init; }

    /// <summary>
    /// Terminal runs since the last success, i.e. the current failure streak. 0 when the
    /// latest run succeeded.
    /// </summary>
    public int ConsecutiveFailures { get; init; }

    public int DurationMs { get; init; }

    public string? Error { get; init; }
}

public sealed record RawDataFreshnessReadModel
{
    public int QueueId { get; init; }

    /// <summary>
    /// The planner's live-tuple estimate of <c>matches</c>, not an exact count. Null when it could
    /// not be read, with <see cref="CountsUnknownReason"/> saying why.
    /// </summary>
    public long? RawMatchCount { get; init; }

    /// <inheritdoc cref="RawMatchCount"/>
    public long? RawParticipantCount { get; init; }

    /// <summary>
    /// Why the two counts are null; null when they were measured. The rest of the block —
    /// the per-platform freshness — does not depend on them.
    /// </summary>
    public string? CountsUnknownReason { get; init; }

    public IReadOnlyList<PlatformRawDataFreshnessReadModel> Platforms { get; init; } = [];
}

public sealed record PlatformRawDataFreshnessReadModel
{
    public string PlatformId { get; init; } = string.Empty;

    public DateTime? LatestMatchStartAtUtc { get; init; }

    public string LatestPatchVersion { get; init; } = string.Empty;
}

public sealed record PipelineGapReadModel
{
    public double? MatchIngestionToMainAnalysisMinutes { get; init; }

    /// <summary>
    /// Minutes between the newest scoped match and the newest <c>main_champion_stats</c>
    /// computation. Null when either side has nothing to measure.
    /// </summary>
    public double? ChampionDataLagMinutes { get; init; }
}
