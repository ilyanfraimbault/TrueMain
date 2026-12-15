using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Observability.Metrics;

/// <summary>
/// How many candidates sat in one status, on one platform, at one hour. Written by the Ingestor's
/// candidate-stock snapshot step and read by the admin candidates panel to chart the funnel's level over
/// time.
///
/// <para>
/// <b>Recorded rather than derived.</b> The stock over time cannot be reconstructed afterwards:
/// <c>main_candidates</c> has no <c>QueuedAtUtc</c> (Scored and Queued are indistinguishable in the
/// past), and pruning and demotion delete rows outright, so a reconstruction would be survivor-biased.
/// Forward-only, like the storage snapshots.
/// </para>
///
/// <para>
/// <b>Hourly, last write wins.</b> Keyed on <see cref="SnapshotHourUtc"/>, so back-to-back pipeline runs
/// refresh the hour's reading instead of appending a point per run. The hour, not the day, because two
/// statuses are transient by construction (Scoring drains <c>New</c> each run, <c>Processing</c> is a
/// claim held for one pass), so a daily reading would show both at 0 forever.
/// </para>
/// </summary>
[BsonIgnoreExtraElements]
public sealed class CandidateStockSnapshotDocument
{
    [BsonId]
    public ObjectId Id { get; set; }

    /// <summary>The snapshot's hour, truncated to the top of the hour UTC. Also the TTL field.</summary>
    [BsonElement("snapshotHourUtc")]
    public DateTime SnapshotHourUtc { get; set; }

    /// <summary>
    /// The platform the count is scoped to. Part of the key rather than pre-summed: a stock summed at write
    /// time could never be broken back down per region.
    /// </summary>
    [BsonElement("platformId")]
    public string PlatformId { get; set; } = string.Empty;

    /// <summary>
    /// The <c>MainCandidateStatus</c> name (<c>New</c>, <c>Scored</c>, …), stored as
    /// text rather than as the enum's integer: this collection is read by an ops panel
    /// and by an operator with a mongo shell, and a document reading <c>status: 2</c>
    /// forces both to know the enum's numbering.
    /// </summary>
    [BsonElement("status")]
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Rows in that status, on that platform, at that instant. An exact <c>count(*)</c>, unlike the storage
    /// snapshot's planner estimate: the whole group-by is one index-only scan.
    /// </summary>
    [BsonElement("count")]
    public long Count { get; set; }

    /// <summary>
    /// Distinct accounts (<c>(PlatformId, Puuid)</c>) holding at least one candidate in that status.
    /// <see cref="Count"/> counts rows, one per (account, champion) pair, so it moves whenever the number of
    /// rows per account does; the two side by side tell a throughput change from a change in rows per
    /// account. Null on older snapshots: unmeasured, not 0.
    /// </summary>
    [BsonElement("accounts")]
    [BsonIgnoreIfNull]
    public long? Accounts { get; set; }

    /// <summary>Wall-clock time the reading was taken, for "last updated" display.</summary>
    [BsonElement("capturedAtUtc")]
    public DateTime CapturedAtUtc { get; set; }
}
