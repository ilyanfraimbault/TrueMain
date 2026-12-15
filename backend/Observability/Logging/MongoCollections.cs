namespace Observability.Logging;

/// <summary>
/// The collections of the <see cref="MongoLoggingOptions.Database"/>. Fixed names, not
/// options: no environment ever renamed one, and the Api and the Ingestor must agree on them.
/// </summary>
public static class MongoCollections
{
    /// <summary>Diagnostic <c>ILogger</c> records.</summary>
    public const string Logs = "logs";

    /// <summary>Lossless operator-action audit events.</summary>
    public const string AuditEvents = "audit_events";

    /// <summary>
    /// Lossless crash reports (one per process crash), written synchronously by
    /// <c>CrashReporter</c> and read by the admin Crashes panel.
    /// </summary>
    public const string Crashes = "crashes";

    /// <summary>
    /// Per-minute Riot API usage rollups, written by the Ingestor's HTTP metrics handler and read by the
    /// admin <c>/ops/riot-usage</c> panel.
    /// </summary>
    public const string RiotApiCallRollups = "riot_api_call_rollups";

    /// <summary>Daily per-table storage snapshots, read by the admin database panel's growth charts and disk forecast.</summary>
    public const string DbTableSizeSnapshots = "db_table_size_snapshots";

    /// <summary>Hourly candidate-stock snapshots, read by the admin candidates panel.</summary>
    public const string CandidateStockSnapshots = "candidate_stock_snapshots";

    /// <summary>Recorded ingestor process runs, read by the admin process panels.</summary>
    public const string ProcessRuns = "process_runs";

    /// <summary>
    /// One header per pipeline iteration, upserted next to every iteration-stamped run so the admin pages
    /// iterations off an index instead of grouping every run. Shares
    /// <see cref="MongoLoggingOptions.ProcessRunsRetention"/>.
    /// </summary>
    public const string ProcessIterations = "process_iterations";

    /// <summary>The "seed by Riot ID" intake queue: functional admin data, not telemetry, so it has no TTL.</summary>
    public const string SeedRequests = "seed_requests";

    /// <summary>
    /// One effective-configuration snapshot per process. Functional operator state, so no TTL: expiring it
    /// would blank the page exactly when the ingestor has been down long enough for an operator to care.
    /// </summary>
    public const string EffectiveConfiguration = "effective_configuration";

    /// <summary>One document per process boot, read back as the deploy markers of the admin charts. Never overwritten.</summary>
    public const string ProcessBoots = "process_boots";

    /// <summary>The desktop app's usage: one document per anonymous install per UTC day.</summary>
    public const string DesktopUsageDays = "desktop_usage_days";

    /// <summary>The desktop installers downloaded from the site, one counter per UTC day, platform and version.</summary>
    public const string DesktopDownloadDays = "desktop_download_days";

    /// <summary>Per-minute rollups of a process's own <c>System.Diagnostics.Metrics</c> meter.</summary>
    public const string MeterRollups = "meter_rollups";

    /// <summary>The Api's per-minute request-latency rollups of the ops routes.</summary>
    public const string RequestLatencyRollups = "request_latency_rollups";

    /// <summary>Every pipeline-health alert the Api sent.</summary>
    public const string HealthAlerts = "health_alerts";

    /// <summary>The health alerter's one state document.</summary>
    public const string HealthAlertState = "health_alert_state";
}
