namespace TrueMain.ReadModels.Ops;

/// <summary>
/// The candidate funnel's level over time: how many rows sat in each
/// <c>MainCandidateStatus</c> at the end of each period, from the hourly snapshots the ingestor
/// records. The companion of <see cref="CandidateFunnelReadModel"/>, which measures flow:
/// neither derives from the other, and a flat level is also what a stalled pipeline produces.
/// <para>
/// Forward-only, never backfilled: nothing before <see cref="EarliestSnapshotAtUtc"/> is
/// filled with zeros. Reconstruction is impossible: <c>main_candidates</c> has no
/// <c>QueuedAtUtc</c>, and pruning and demotion delete rows.
/// </para>
/// </summary>
public sealed record CandidateStockReadModel
{
    /// <summary>One point per period, oldest first, empty before the first snapshot.</summary>
    public IReadOnlyList<CandidateStockBucket> Buckets { get; init; } = [];

    /// <summary>The requested window, after clamping.</summary>
    public int WindowDays { get; init; }

    /// <summary>
    /// The snapshot collection's TTL in days, so the panel can say why a window came back shorter.
    /// </summary>
    public int RetentionDays { get; init; }

    /// <summary>
    /// The oldest snapshot in the window, or null when there is none: where the series begins.
    /// </summary>
    public DateTime? EarliestSnapshotAtUtc { get; init; }

    /// <summary>
    /// Wall-clock time of the most recent reading, for the panel's "as of" line. Null
    /// when the step has never run.
    /// </summary>
    public DateTime? LatestSnapshotAtUtc { get; init; }
}

/// <summary>
/// One period's level, summed across platforms.
/// <para>
/// Sampled, never summed across time: a period holding several hourly readings reports its
/// last one, since a stock is a level. Across platforms within one reading the counts are
/// summed, as disjoint populations at one instant.
/// </para>
/// <para>
/// Every status is present on every bucket, zeros included: a recorded zero is a measurement,
/// while an unmeasured period is absent from <see cref="CandidateStockReadModel.Buckets"/>.
/// </para>
/// <para>
/// The status counts are candidate rows, one per (account, champion), so they also move with
/// the rows per account; <see cref="Accounts"/> carries the same reading in distinct accounts.
/// </para>
/// </summary>
public sealed record CandidateStockBucket(
    string Bucket,
    long New,
    long Scored,
    long Queued,
    long Processing,
    long Validated,
    DateTime SampledAtUtc,
    CandidateStockAccounts? Accounts = null);

/// <summary>
/// The same reading counted in distinct accounts, <c>(PlatformId, Puuid)</c>. Null on a bucket
/// whose reading predates the figure. The statuses overlap in this unit (one account can have a
/// Validated and a Queued champion), so they must not be added up into a total.
/// </summary>
public sealed record CandidateStockAccounts(
    long New,
    long Scored,
    long Queued,
    long Processing,
    long Validated);
