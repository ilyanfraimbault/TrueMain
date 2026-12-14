namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Candidate-pipeline throughput over time: how many candidates entered, were promoted, cleared
/// ingestion and were demoted per period. A funnel can be full and stalled, which a status list
/// cannot show.
/// </summary>
/// <remarks>
/// <para>
/// Read from the recorded process-run summaries in Mongo, never from <c>main_candidates</c>
/// counts: retention prunes candidates, which would under-report past periods, while a run
/// summary is written once and never rewritten.
/// </para>
/// <para>
/// The series is therefore bounded by the <c>process_runs</c> TTL (<see cref="RetentionDays"/>).
/// Beyond it there are no runs to read, which is not a period where nothing happened; see
/// <see cref="EarliestRunAtUtc"/>.
/// </para>
/// </remarks>
public sealed record CandidateFunnelReadModel
{
    /// <summary>
    /// The series, oldest first, contiguous from the oldest run on record to the current period.
    /// Quiet periods inside that range are real zeros.
    /// </summary>
    public IReadOnlyList<CandidateFunnelBucket> Buckets { get; init; } = [];

    /// <summary>The window the caller asked for, in days, after clamping.</summary>
    public int WindowDays { get; init; }

    /// <summary>
    /// How long <c>process_runs</c> keeps a run. A larger <see cref="WindowDays"/> cannot be
    /// answered, and the panel states the bound rather than drawing zero throughput.
    /// </summary>
    public int RetentionDays { get; init; }

    /// <summary>
    /// Start of the oldest run in the window: the earliest period this series can speak for. Null
    /// when no run survives in the window, an empty range rather than a range of zeros.
    /// </summary>
    public DateTime? EarliestRunAtUtc { get; init; }

    /// <summary>
    /// Start of the first run whose summary carried the validated counter. Buckets entirely before
    /// it have a null <see cref="CandidateFunnelBucket.Validated"/>: unmeasured is not a measured
    /// zero. Null when no run measured it yet.
    /// </summary>
    /// <remarks>
    /// The bucket containing this instant is reported even though it is partial, the normal shape
    /// of any forward-only counter.
    /// </remarks>
    public DateTime? ValidatedFirstMeasuredAtUtc { get; init; }
}

/// <summary>
/// One period of the funnel. Intake is split by producing process because the sources fail
/// independently.
/// </summary>
/// <param name="Bucket">Period start, ISO-8601 UTC.</param>
/// <param name="IntakeLadder">
/// Candidates inserted by ladder discovery (<c>Discovery</c>, summed over platforms).
/// </param>
/// <param name="IntakeHarvest">
/// Candidates inserted by the orphan-participant harvest (<c>Harvest</c>).
/// </param>
/// <param name="IntakeManual">
/// Candidates queued by an operator's manual seed (<c>ManualSeed</c>). Queued, not inserted:
/// a manual seed promotes rows discovery may already have created.
/// </param>
/// <param name="Scored">Candidates scored by <c>Scoring</c>, summed over platforms.</param>
/// <param name="Promoted">
/// Candidates <c>Scoring</c> queued for ingestion (the per-platform top-N). The gap against
/// <paramref name="Scored"/> is the competitive cut, not a failure.
/// </param>
/// <param name="Validated">
/// Accounts whose candidates cleared ingestion (<c>MatchIngestion</c>). Null, not zero, for
/// periods before the counter existed; see
/// <see cref="CandidateFunnelReadModel.ValidatedFirstMeasuredAtUtc"/>.
/// </param>
/// <param name="Demoted">
/// Accounts <c>MainAnalysis</c> demoted back out of Validated on a critical play rate: the
/// funnel's only negative outcome, since there is no rejection verdict.
/// </param>
/// <param name="Runs">
/// Runs of any contributing process that started in this period. Zero separates "the pipeline
/// did not run" from "it ran and moved nothing".
/// </param>
public sealed record CandidateFunnelBucket(
    string Bucket,
    long IntakeLadder,
    long IntakeHarvest,
    long IntakeManual,
    long Scored,
    long Promoted,
    long? Validated,
    long Demoted,
    int Runs);
