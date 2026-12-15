using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Observability.Metrics;

/// <summary>
/// One day's storage footprint for one Postgres table or one Mongo collection, in
/// <c>db_table_size_snapshots</c>. Written by the Ingestor's storage-snapshot step (a day-keyed upsert
/// per table) and read by the admin database panel for the growth charts and the disk-exhaustion
/// forecast. In Mongo like the other metrics: append-only, time-ordered, no joins, and pruned by a
/// native TTL index.
///
/// <para>
/// <b>Daily granularity, last write wins.</b> The pipeline re-runs many times a day, so the document is
/// keyed on <see cref="SnapshotDateUtc"/> (midnight UTC): repeated runs overwrite the day's reading,
/// and the series stays one point per table per day.
/// </para>
/// </summary>
public sealed class DbTableSizeSnapshotDocument
{
    [BsonId]
    public ObjectId Id { get; set; }

    /// <summary>The snapshot's day, truncated to midnight UTC. Also the TTL field.</summary>
    [BsonElement("snapshotDateUtc")]
    public DateTime SnapshotDateUtc { get; set; }

    /// <summary>
    /// Which engine the row measures: <c>postgres</c> or <c>mongo</c> (see <see cref="StorageEngines"/>).
    /// Part of the day-keyed upsert key because the two engines can share names, and the retained history
    /// holds both readings for some, so one would otherwise overwrite the other.
    ///
    /// <para>
    /// Older documents carry no field and are Postgres rows by construction, which is why the property
    /// defaults to <c>postgres</c>.
    /// </para>
    /// </summary>
    [BsonElement("engine")]
    public string Engine { get; set; } = StorageEngines.Postgres;

    /// <summary>The Postgres table name, or the Mongo collection name.</summary>
    [BsonElement("tableName")]
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// Planner live-tuple estimate (<c>pg_stat_user_tables.n_live_tup</c>), not an
    /// exact count — the same caveat the live panel carries, and the reason the
    /// derived "rows per day" is a trend indicator rather than an audit figure. Can
    /// read 0 until the table has been analysed.
    /// </summary>
    [BsonElement("rowEstimate")]
    public long RowEstimate { get; set; }

    /// <summary>
    /// Everything the object costs on disk: heap + indexes + TOAST
    /// (<c>pg_total_relation_size</c>) for Postgres, compressed storage + indexes
    /// (<c>$collStats.storageStats</c>) for Mongo.
    /// </summary>
    [BsonElement("totalBytes")]
    public long TotalBytes { get; set; }

    /// <summary>The object itself, without its indexes.</summary>
    [BsonElement("tableBytes")]
    public long TableBytes { get; set; }

    [BsonElement("indexBytes")]
    public long IndexBytes { get; set; }

    /// <summary>
    /// The whole engine's footprint at snapshot time, denormalised onto every row of the day for that
    /// engine: <c>pg_database_size(current_database())</c> for Postgres, <c>dbStats</c> storage + index
    /// size for Mongo. Not derived by summing <see cref="TotalBytes"/>: that sum only covers
    /// <c>public</c>-schema user tables, and the forecast has to project what actually fills the volume
    /// (catalogs, WAL-adjacent files and the rest included).
    ///
    /// <para>
    /// Per engine, so the disk total is the sum across engines for the day, never the max: both engines
    /// sit on the same volume.
    /// </para>
    /// </summary>
    [BsonElement("databaseBytes")]
    public long DatabaseBytes { get; set; }

    /// <summary>Wall-clock time the reading was taken, for "last updated" display.</summary>
    [BsonElement("capturedAtUtc")]
    public DateTime CapturedAtUtc { get; set; }
}
