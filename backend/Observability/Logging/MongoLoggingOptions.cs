using Microsoft.Extensions.Logging;

namespace Observability.Logging;

/// <summary>
/// Configuration for the MongoDB logging store, crash reports and the operator audit log,
/// bound from the <c>MongoLogging</c> section so the API and the Ingestor read the same keys.
/// Collection names are fixed in <see cref="MongoCollections"/>.
/// </summary>
public sealed class MongoLoggingOptions
{
    public const string SectionName = "MongoLogging";

    /// <summary>
    /// MongoDB connection string. When blank the provider is still registered but drops every
    /// record, so a host without Mongo boots cleanly.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>Database every <see cref="MongoCollections"/> collection lives in.</summary>
    public string Database { get; set; } = "truemain_logs";

    /// <summary>
    /// Retention of <c>audit_events</c> (TTL on <c>timestampUtc</c>). Zero keeps it indefinitely,
    /// the default: an audit log should not forget. A positive window enables the TTL; zero drops it again.
    /// </summary>
    public TimeSpan AuditRetention { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Retention of boots that did not change their process's version (partial TTL on
    /// <c>startedAtUtc</c>). Zero or negative disables it.
    /// </summary>
    public TimeSpan ProcessBootRestartsRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>
    /// Retention of <c>desktop_usage_days</c> (TTL on <c>dayUtc</c>). Thirteen months: the documents
    /// carry a per-device identifier, and the CNIL consent exemption allows keeping one no longer.
    /// Zero or negative disables it.
    /// </summary>
    public TimeSpan DesktopUsageRetention { get; set; } = TimeSpan.FromDays(395);

    /// <summary>
    /// Retention of <c>desktop_download_days</c>. Zero keeps it for good: a count per day and
    /// platform identifies nobody.
    /// </summary>
    public TimeSpan DesktopDownloadsRetention { get; set; } = TimeSpan.Zero;

    /// <summary>Retention of <c>meter_rollups</c> (TTL on <c>bucketStartUtc</c>). Zero or negative disables it.</summary>
    public TimeSpan MeterRollupsRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Retention of <c>request_latency_rollups</c> (TTL on <c>bucketStartUtc</c>). Zero or negative disables it.</summary>
    public TimeSpan RequestLatencyRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Retention of <c>health_alerts</c> (TTL on <c>sentAtUtc</c>). Zero or negative disables it.</summary>
    public TimeSpan HealthAlertsRetention { get; set; } = TimeSpan.FromDays(90);

    /// <summary>
    /// Master switch. When false, or when <see cref="ConnectionString"/> is blank, every record is dropped.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Diagnostic records below this level are not persisted. Registered ops events
    /// (<see cref="OpsEvents"/>) are persisted from Information up regardless, so pipeline milestones
    /// reach the admin Logs panel. <see cref="LogLevel.None"/> disables persistence entirely, ops events included.
    /// </summary>
    public LogLevel MinimumLevel { get; set; } = LogLevel.Warning;

    /// <summary>
    /// Capacity of the in-memory channel between the logger and the drain loop. When full, the
    /// oldest record is dropped so a burst never exhausts memory or blocks the caller.
    /// </summary>
    public int Capacity { get; set; } = 10_000;

    /// <summary>Maximum records flushed to Mongo in a single batch insert.</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>How long the drain loop waits to fill a batch before flushing a partial one.</summary>
    public TimeSpan FlushInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Retention of the diagnostic <c>logs</c> (TTL on <c>timestampUtc</c>). Zero or negative disables it.</summary>
    public TimeSpan LogsRetention { get; set; } = TimeSpan.FromDays(90);

    /// <summary>
    /// Retention of <c>riot_api_call_rollups</c> (TTL on <c>bucketStartUtc</c>). Matches the admin
    /// panel's widest window. Zero or negative disables it.
    /// </summary>
    public TimeSpan RiotApiCallsRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>
    /// Retention of <c>db_table_size_snapshots</c> (TTL on <c>snapshotDateUtc</c>). Long because the
    /// series is read to extrapolate growth, and a short fit swings with one backfill or retention pass.
    /// Zero or negative disables it.
    /// </summary>
    public TimeSpan DbTableSizeSnapshotsRetention { get; set; } = TimeSpan.FromDays(365);

    /// <summary>Retention of <c>candidate_stock_snapshots</c> (TTL on <c>snapshotHourUtc</c>). Zero or negative disables it.</summary>
    public TimeSpan CandidateStockSnapshotsRetention { get; set; } = TimeSpan.FromDays(90);

    /// <summary>Retention of <c>process_runs</c> (TTL on <c>startedAtUtc</c>). Zero or negative disables it.</summary>
    public TimeSpan ProcessRunsRetention { get; set; } = TimeSpan.FromDays(180);

    /// <summary>Retention of <c>crashes</c> (TTL on <c>timestampUtc</c>). Zero or negative disables it.</summary>
    public TimeSpan CrashesRetention { get; set; } = TimeSpan.FromDays(365);

    /// <summary>
    /// Directory of the durable crash files (<c>{Process}.crash.jsonl</c>) and per-process sentinels.
    /// Must be writable by the non-root <c>app</c> user and on a volume that survives container
    /// recreation. Blank disables the file sink; the Mongo copy still works.
    /// </summary>
    public string CrashFilePath { get; set; } = "/home/app/crashes";

    /// <summary>Size in bytes at which a crash file rolls to <c>{Process}.crash.1.jsonl</c> (one generation kept).</summary>
    public long CrashFileMaxBytes { get; set; } = 5_000_000;

    /// <summary>Number of recent log records (Information and above) attached to a crash report.</summary>
    public int CrashLogTailSize { get; set; } = 200;

    /// <summary>
    /// Timeout of the synchronous Mongo write of a crash report, so a Mongo outage cannot hang a
    /// dying process. The file copy is written first, so a timed-out write loses nothing.
    /// </summary>
    public TimeSpan CrashMongoWriteTimeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Stamped onto every persisted record's <c>processName</c> ("Api", "Ingestor"). Null leaves it empty.</summary>
    public string? ProcessName { get; set; }

    /// <summary>
    /// True only when logging is enabled and a connection string is present: the single gate the
    /// provider, sink and audit writer share.
    /// </summary>
    public bool IsActive => Enabled && !string.IsNullOrWhiteSpace(ConnectionString);
}
