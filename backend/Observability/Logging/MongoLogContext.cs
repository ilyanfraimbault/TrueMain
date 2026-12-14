using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Observability.Logging.Crash;
using Observability.Metrics;
using Observability.Ops;

namespace Observability.Logging;

/// <summary>
/// Singleton holder of the shared <see cref="IMongoClient"/> and the collections behind TrueMain's
/// observability stores, so every sink, writer and query reuses one driver client and its connection pool.
/// </summary>
/// <remarks>
/// The client is created lazily and only when <see cref="MongoLoggingOptions.IsActive"/>; when inactive
/// <see cref="IsActive"/> is false and the collection accessors throw, so callers must gate on it. The
/// logging collections' index bootstrap lives in <c>MongoLogContext.Indexes.cs</c>; every other
/// collection's is in the store that writes it.
/// </remarks>
public sealed partial class MongoLogContext : IDisposable
{
    /// <summary>The options this context was built from, for the stores that keep their own collection.</summary>
    internal MongoLoggingOptions Options { get; }
    private readonly IMongoClient? _client;
    private readonly IMongoDatabase? _database;

    public MongoLogContext(IOptions<MongoLoggingOptions> options)
    {
        Options = options.Value;

        if (!Options.IsActive)
        {
            return;
        }

        _client = new MongoClient(Options.ConnectionString);
        _database = _client.GetDatabase(Options.Database);
        Logs = _database.GetCollection<MongoLogDocument>(MongoCollections.Logs);
        AuditEvents = _database.GetCollection<AuditEventDocument>(MongoCollections.AuditEvents);
        RiotApiCallRollups = _database.GetCollection<RiotApiCallRollupDocument>(MongoCollections.RiotApiCallRollups);
        Crashes = _database.GetCollection<CrashReportDocument>(MongoCollections.Crashes);
        DbTableSizeSnapshots =
            _database.GetCollection<DbTableSizeSnapshotDocument>(MongoCollections.DbTableSizeSnapshots);
        CandidateStockSnapshots =
            _database.GetCollection<CandidateStockSnapshotDocument>(MongoCollections.CandidateStockSnapshots);
        ProcessRuns = _database.GetCollection<ProcessRunDocument>(MongoCollections.ProcessRuns);
        SeedRequests = _database.GetCollection<SeedRequestDocument>(MongoCollections.SeedRequests);
        EffectiveConfigurations =
            _database.GetCollection<EffectiveConfigurationDocument>(MongoCollections.EffectiveConfiguration);
    }

    /// <summary>True when a Mongo client was created (logging enabled + connection string present).</summary>
    public bool IsActive => _database is not null;

    /// <summary>
    /// The raw database handle, for callers that need an admin command (the storage-stats reader's
    /// <c>dbStats</c>) or a collection this context does not model.
    /// </summary>
    internal IMongoDatabase Database => _database ?? throw Inactive();

    // The collection wrappers are cached in the backing field: GetCollection<T>() allocates a fresh
    // wrapper per call, and the collections are hit on every flush. The field stays null when the context
    // is inactive, so the getter throws to keep the inactive guard.
    public IMongoCollection<MongoLogDocument> Logs
    {
        get => field ?? throw Inactive();
        private init;
    }

    public IMongoCollection<AuditEventDocument> AuditEvents
    {
        get => field ?? throw Inactive();
        private init;
    }

    /// <summary>
    /// Per-minute Riot API usage rollups, written by the Ingestor's <c>RiotApiMetricsSink</c> and read by
    /// the admin <c>/ops/riot-usage</c> panel.
    /// </summary>
    public IMongoCollection<RiotApiCallRollupDocument> RiotApiCallRollups
    {
        get => field ?? throw Inactive();
        private init;
    }

    /// <summary>
    /// Crash reports, written synchronously by <c>CrashReporter</c> and read by the admin Crashes panel.
    /// </summary>
    public IMongoCollection<CrashReportDocument> Crashes
    {
        get => field ?? throw Inactive();
        private init;
    }

    /// <summary>
    /// Daily per-table storage snapshots, written by the Ingestor's storage-snapshot step and read by the
    /// admin database panel's growth charts and disk forecast.
    /// </summary>
    public IMongoCollection<DbTableSizeSnapshotDocument> DbTableSizeSnapshots
    {
        get => field ?? throw Inactive();
        private init;
    }

    /// <summary>
    /// Hourly candidate-stock snapshots (one hour-keyed upsert per platform and status), read by the admin
    /// candidates panel to chart the funnel's level over time.
    /// </summary>
    public IMongoCollection<CandidateStockSnapshotDocument> CandidateStockSnapshots
    {
        get => field ?? throw Inactive();
        private init;
    }

    /// <summary>
    /// Recorded ingestor process runs, written by the Ingestor's
    /// <c>ProcessRunRecorder</c> and read by the admin process panels.
    /// </summary>
    public IMongoCollection<ProcessRunDocument> ProcessRuns
    {
        get => field ?? throw Inactive();
        private init;
    }

    /// <summary>
    /// The "seed by Riot ID" intake queue: written by the API, claimed and resolved by the Ingestor's
    /// <c>ManualSeedProcess</c>, read by the admin.
    /// </summary>
    public IMongoCollection<SeedRequestDocument> SeedRequests
    {
        get => field ?? throw Inactive();
        private init;
    }

    /// <summary>
    /// One effective-configuration snapshot per process, published by the Ingestor at each boot and read
    /// by the Api for the admin configuration page. The Api's own half is built live and never goes
    /// through here.
    /// </summary>
    public IMongoCollection<EffectiveConfigurationDocument> EffectiveConfigurations
    {
        get => field ?? throw Inactive();
        private init;
    }

    private static InvalidOperationException Inactive() =>
        new("MongoLogContext is inactive: MongoLogging is disabled or has no ConnectionString. " +
            "Gate on IsActive before accessing collections.");

    /// <summary>
    /// Disposes the owned <see cref="IMongoClient"/> so the driver's connection
    /// pool and background monitoring threads are torn down (CA2213). The DI
    /// container disposes this singleton on host shutdown.
    /// </summary>
    public void Dispose()
    {
        // Pattern-matched so this stays correct even if the abstraction is not disposable.
        if (_client is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
