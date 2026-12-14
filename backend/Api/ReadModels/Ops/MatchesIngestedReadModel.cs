namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Match ingestion throughput over time: how many matches the pipeline ingested per period.
/// <para>
/// Not the question <c>/ops/stats/matches-over-time</c> answers: that one buckets game start
/// times, which barely move when ingestion stalls. This one buckets the ingestor's own runs, so
/// it answers "did the pipeline keep up".
/// </para>
/// <para>
/// Sourced from the recorded run summaries in Mongo, not <c>matches.CreatedAtUtc</c>: retention
/// deletes matches, so an old bucket would shrink over time, while a run summary is never rewritten.
/// </para>
/// </summary>
public sealed record MatchesIngestedReadModel
{
    /// <summary>
    /// One bucket per period, oldest first. Periods inside the observed range with no runs are
    /// present with zero counters, so a stall stays visible.
    /// </summary>
    public IReadOnlyList<MatchesIngestedBucket> Buckets { get; init; } = [];

    /// <summary>The effective window in days, after clamping the caller's request.</summary>
    public int WindowDays { get; init; }

    /// <summary>
    /// How far back run history can go: the <c>process_runs</c> TTL, in days, so the panel states
    /// the bound instead of drawing an empty tail as zero ingestion.
    /// </summary>
    public int RetentionDays { get; init; }

    /// <summary>
    /// Start of the oldest run seen, or <see langword="null"/> when the window holds none.
    /// Zero-filling starts here: an older period was not measured, not idle.
    /// </summary>
    public DateTime? EarliestRunAtUtc { get; init; }
}

/// <summary>
/// One period's ingestion counters, summed over every run that started in it.
/// </summary>
/// <param name="Bucket">
/// ISO-8601 UTC period start (<c>yyyy-MM-ddTHH:mm:ssZ</c>), the key shape
/// <c>/ops/stats/matches-over-time</c> emits. Weeks start on Monday, like Postgres'
/// <c>date_trunc('week')</c>; Mongo's <c>$dateTrunc</c> defaults to Sunday.
/// </param>
/// <param name="MatchesInserted">
/// Matches newly written in the period. The headline number.
/// </param>
/// <param name="MatchesSkipped">
/// Matches the pipeline saw and did not write because they were already ingested. Inserted
/// alone cannot tell "nothing to do" from "working hard and storing nothing".
/// </param>
/// <param name="TimelinesUpdated">Timelines fetched and attached in the period.</param>
/// <param name="Runs">
/// Ingestion runs started in the period, summary or not. Runs without inserts is a signal; no
/// runs at all is a stopped ingestor.
/// </param>
public sealed record MatchesIngestedBucket(
    string Bucket,
    long MatchesInserted,
    long MatchesSkipped,
    long TimelinesUpdated,
    int Runs);
