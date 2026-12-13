namespace TrueMain.ReadModels.Ops;

/// <summary>
/// How long candidates currently in <c>main_candidates</c> took to move through the queue:
/// discovery to scoring, then scoring to validated.
/// </summary>
/// <remarks>
/// A snapshot over retained rows, not a historical series, and labelled as one wherever shown.
/// Pruning removes stale never-promoted candidates, so the survivors skew towards those that
/// moved: read it as "how fast the queue serves what is in it", not "how long a candidate waits".
/// </remarks>
public sealed record CandidateQueueLatencyReadModel
{
    /// <summary>
    /// Discovery to scoring, over candidates that have been scored. Measured from
    /// <c>DiscoveredAtUtc</c> to <c>ScoredAtUtc</c>.
    /// </summary>
    public CandidateLatencyLeg DiscoveredToScored { get; init; } = CandidateLatencyLeg.Empty;

    /// <summary>
    /// Scoring to clearing ingestion, over candidates that have been validated. Measured from
    /// <c>ScoredAtUtc</c> to <c>ValidatedAtUtc</c>. An empty leg means "not measured yet", which
    /// is why <see cref="CandidateLatencyLeg.Samples"/> is reported beside the percentiles.
    /// </summary>
    public CandidateLatencyLeg ScoredToValidated { get; init; } = CandidateLatencyLeg.Empty;

    /// <summary>
    /// Candidate rows currently retained: the population every leg above is drawn from.
    /// </summary>
    public long RetainedCandidates { get; init; }

    /// <summary>When the snapshot was taken.</summary>
    public DateTime AsOfUtc { get; init; }
}

/// <summary>
/// One leg of the queue, as a median and a p90 in seconds. Both are null when
/// <paramref name="Samples"/> is 0, which is not a latency of zero.
/// </summary>
/// <param name="Samples">Candidate rows that carried both ends of the leg.</param>
/// <param name="MedianSeconds">The typical wait.</param>
/// <param name="P90Seconds">
/// The slow tail: a backed-up queue shows as the two diverging, which a median alone hides.
/// </param>
public sealed record CandidateLatencyLeg(long Samples, double? MedianSeconds, double? P90Seconds)
{
    public static CandidateLatencyLeg Empty { get; } = new(0, null, null);
}
