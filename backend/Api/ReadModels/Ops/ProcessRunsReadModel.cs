using System.Text.Json;
using Observability.Ops;

namespace TrueMain.ReadModels.Ops;

/// <summary>
/// One page of individual process runs, newest first. <see cref="Total"/> counts every run
/// matching the active filters, for the pager.
/// </summary>
public sealed record ProcessRunsReadModel
{
    public IReadOnlyList<ProcessRunReadModel> Runs { get; init; } = [];

    public long Total { get; init; }

    public int Page { get; init; }

    public int PageSize { get; init; }
}

/// <summary>
/// A single recorded process run. A stale-heartbeat <c>Running</c> row reads "Abandoned" here
/// even though its stored status is still <c>Running</c>. <see cref="Summary"/> is the run's
/// JSONB payload, verbatim.
/// </summary>
public sealed record ProcessRunReadModel
{
    public Guid Id { get; init; }

    public string ProcessName { get; init; } = string.Empty;

    public DateTime StartedAtUtc { get; init; }

    /// <summary>When the run settled; null while it is still running.</summary>
    public DateTime? FinishedAtUtc { get; init; }

    public int DurationMs { get; init; }

    public ProcessRunStatus Status { get; init; }

    public string? Error { get; init; }

    public string? Host { get; init; }

    /// <summary>
    /// The job mode the pass was running (<c>Full</c>, <c>FetchLane</c>, <c>AggregateLane</c>, or a
    /// single-process mode), or null for older runs. Without it a complete fetch-lane pass looks like
    /// a full pass that stopped halfway.
    /// </summary>
    public string? JobMode { get; init; }

    /// <summary>
    /// Last liveness heartbeat of an in-flight run, or null for runs that never beat. A stale one is
    /// already aged out to "Abandoned" in <see cref="Status"/>.
    /// </summary>
    public DateTime? LastHeartbeatAtUtc { get; init; }

    public JsonElement? Summary { get; init; }

    /// <summary>
    /// How this run compares with the recent successful runs of the same process and mode, or null
    /// when it is not a successful run or that history is too short.
    /// </summary>
    public ProcessRunBaselineReadModel? Baseline { get; init; }
}

/// <summary>
/// A successful run measured against the median of the last
/// <see cref="SampleCount"/> successful runs of the same process and job mode.
/// <see cref="Counters"/> is keyed by the summary's own top-level numeric property
/// names, verbatim; a counter is absent when too few of those runs recorded it.
/// </summary>
public sealed record ProcessRunBaselineReadModel
{
    public int SampleCount { get; init; }

    public ProcessRunMetricBaselineReadModel? Duration { get; init; }

    public IReadOnlyDictionary<string, ProcessRunMetricBaselineReadModel> Counters { get; init; }
        = new Dictionary<string, ProcessRunMetricBaselineReadModel>();
}

/// <summary>
/// One metric of a run against its recent median. <see cref="Deviation"/> is the relative gap
/// (<c>1.8</c> = 180 % above the median), null when the median is zero and the value is not;
/// <see cref="Flagged"/> says it crossed the policy thresholds, so the admin never re-derives them.
/// </summary>
public sealed record ProcessRunMetricBaselineReadModel
{
    public double Median { get; init; }

    public double? Deviation { get; init; }

    public bool Flagged { get; init; }
}

/// <summary>
/// Per-process summary over the rollup window, which follows the caller's <c>since</c>
/// (unbounded when omitted, so the failure count is then an all-time total). The window counts
/// only runs starting inside it; <see cref="LastStatus"/>, <see cref="LastRunAtUtc"/> and
/// <see cref="LastSuccessAtUtc"/> are unbounded, so an idle process still reports its last state.
/// </summary>
public sealed record ProcessRunRollupReadModel
{
    public string ProcessName { get; init; } = string.Empty;

    public ProcessRunStatus LastStatus { get; init; }

    public DateTime LastRunAtUtc { get; init; }

    public DateTime? LastSuccessAtUtc { get; init; }

    public int FailureCountInWindow { get; init; }

    public int RunCountInWindow { get; init; }

    /// <summary>
    /// Fraction of in-window runs that failed, in <c>[0, 1]</c>; 0 when no runs fall inside the window.
    /// </summary>
    public double FailureRateInWindow { get; init; }

    /// <summary>
    /// Red when the latest run failed, amber when it did not but the window's failure rate
    /// reached <c>ProcessRunsQueryService.DegradedFailureRate</c>, green otherwise.
    /// </summary>
    public DetectorStatus Health { get; init; }
}
