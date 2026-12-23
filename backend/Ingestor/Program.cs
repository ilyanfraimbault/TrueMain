using Data;
using Data.Statics;
using Ingestor;
using Ingestor.FetchWorkers;
using Ingestor.Options;
using Ingestor.Persistence;
using Ingestor.Processes;
using Ingestor.Processes.Components.Coverage;
using Ingestor.Processes.Components.Discovery;
using Ingestor.Processes.Components.MainAnalysis;
using Ingestor.Processes.Components.MatchIngestion;
using Ingestor.Processes.Components.PatternAggregation;
using Ingestor.Riot;
using Ingestor.Services;
using Microsoft.Extensions.Options;
using Observability.Configuration;
using Observability.Logging;
using Observability.Logging.Crash;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddValidatedOptions(builder.Configuration);
builder.Services.AddOptions<DatabaseOptions>()
    .Bind(builder.Configuration.GetSection(DatabaseOptions.SectionName));

// The three typed Riot clients on the one shared pipeline: limiter, resilience, observer,
// metrics (RiotClientServiceCollectionExtensions says why in that order).
builder.Services.AddRiotClient<IRiotMatchClient, RiotMatchClient>();
builder.Services.AddRiotClient<IRiotPlatformClient, RiotPlatformClient>();
builder.Services.AddRiotClient<IRiotAccountClient, RiotAccountClient>();

// Single clock source: every component that needs "now" injects TimeProvider instead of reading
// DateTime.UtcNow, so time-dependent logic can be frozen under test.
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddScoped<ILadderDiscoveryService, LadderDiscoveryService>();
builder.Services.AddScoped<IAccountUpsertService, AccountUpsertService>();
builder.Services.AddScoped<ICandidateUpsertService, CandidateUpsertService>();
builder.Services.AddScoped<IParticipantHarvestService, ParticipantHarvestService>();
builder.Services.AddScoped<IRankSnapshotWriter, RankSnapshotWriter>();

builder.Services.AddScoped<IMatchClaimService, MatchClaimService>();
builder.Services.AddScoped<IMatchSnapshotWriter, MatchSnapshotWriter>();
builder.Services.AddScoped<ITimelineIngestionService, TimelineIngestionService>();
builder.Services.AddScoped<IAccountValidationService, AccountValidationService>();
builder.Services.AddSingleton<MatchFetchWorkerPool>();
// One brake for every worker, so a backpressure transition is announced once.
builder.Services.AddSingleton<IHostResourceProbe, HostResourceProbe>();
builder.Services.AddSingleton<IngestionBackpressure>();

builder.Services.AddScoped<IMainStatsCalculator, MainStatsCalculator>();
builder.Services.AddScoped<IChampionCoverageProvider, ChampionCoverageProvider>();
// Static game data (CommunityDragon item metadata, Data Dragon statics and item stats) rides one client
// behind the standard resilience handler: community-run or static CDNs, flakier than the Riot API and
// late on patch day, with no Retry-After semantics. The providers load with CancellationToken.None (the
// in-flight task is shared), so the pipeline's total timeout and the client timeout are the only bounds.
builder.Services
    .AddHttpClient(StaticGameDataServiceCollectionExtensions.ClientName, ConfigureCommunityDragonClient)
    .AcceptCompressedResponses()
    .AddCommunityDragonResilienceHandler();
builder.Services.AddStaticGameData(provider => provider.GetRequiredService<IHttpClientFactory>()
    .CreateClient(StaticGameDataServiceCollectionExtensions.ClientName));
builder.Services.AddScoped<ChampionPatternSourceRowReader>();
builder.Services.AddScoped<ChampionPatternAggregateBuilder>();
builder.Services.AddScoped<ChampionPatternAggregatePersister>();
builder.Services.AddScoped<ChampionDimensionResolver>();

// The iteration id is set by the Worker per pass and read by the recorder, both
// singletons; the AsyncLocal inside keeps the value isolated to each pass's flow.
builder.Services.AddSingleton<IterationContext>();
builder.Services.AddSingleton<IProcessRunRecorder, ProcessRunRecorder>();
// Same shape as IterationContext, carrying the running process's name so RiotApiMetricsHandler can
// attribute Riot API consumption per caller.
builder.Services.AddSingleton<ICallerContext, CallerContext>();
builder.Services.AddIngestorProcesses();

builder.Services.AddTrueMainData(builder.Configuration);
// Startup migrations run as the first hosted service, so they finish before the Worker touches the
// schema. Gated on Database:ApplyMigrationsOnStartup, which prod and preprod keep disabled.
builder.Services.AddDatabaseMigrationsOnStartup();

builder.Services.AddSingleton<IDataSessionFactory, DataSessionFactory>();

// Persist Warning+ logs to MongoDB, so process failures are queryable from /ops/logs. Also exposes the
// IAuditLog used by ManualSeedProcess. ProcessName tags diagnostic rows apart from the API's.
builder.Services.AddMongoLogging(builder.Configuration, processName: "Ingestor");
// Durable crash capture (file first, then Mongo): a fault that escapes the worker, or an OOM/SIGKILL the
// restart policy hides, leaves a record.
builder.Services.AddCrashReporting();
// Publishes this process's bound options to Mongo once at boot for the admin configuration page; the Api
// cannot introspect this container's options. Registered ahead of the Worker: hosted services start in
// registration order, and the Worker can end the process after its first pass.
builder.Services.AddEffectiveConfigurationPublisher(IngestorEffectiveConfigurationCatalog.Instance);
// Appends this boot's version to the boot log the admin deploy markers read, keyed by the job mode
// because the fetch and aggregate lanes are two containers of one image.
builder.Services.AddProcessBootRecorder(
    services => JobModeParser.Parse(services.GetRequiredService<IOptions<JobOptions>>().Value.Mode).ToString());
// AddMetrics registers the IMeterFactory the "TrueMain.Ingestor" meter is built from, so the meter lives
// as long as the host. Idempotent (TryAdd); explicit here to sit next to its consumer.
builder.Services.AddMetrics();
builder.Services.AddSingleton<IngestorMetrics>();
// Folds that meter into per-minute Mongo rollups the admin reads. Ahead of the Worker so it stops after
// it, and the final flush holds the last pass's measurements.
builder.Services.AddHostedService<IngestorMeterExporter>();

// Resolved once from INGESTOR_HEARTBEAT_PATH: the environment is process-global and a worker is not.
builder.Services.AddSingleton<IHeartbeatFile, EnvironmentHeartbeatFile>();

// The work is cooperative (stoppingToken is threaded everywhere, every write is transactional), so a
// stop needs time to unwind, record the cancelled run and let the in-flight transaction settle. This
// budget sits below the compose files' stop grace period so the host finishes on its own terms rather
// than being killed mid-finalisation. Only a ceiling: a cancelled pass normally stops in seconds.
builder.Services.Configure<HostOptions>(options =>
    options.ShutdownTimeout = TimeSpan.FromSeconds(100));

builder.Services.AddHostedService<Worker>();

var host = builder.Build();

// Wire the process-level crash hooks and the unclean-shutdown sentinel before the
// host runs, so a startup fault (a failed migration included) or a background-thread
// throw is captured.
host.Services.UseProcessCrashCapture();

// Resolved before Run: a failed start disposes the provider, so resolving inside the
// catch would throw ObjectDisposedException and mask the real fault.
var crashReporter = host.Services.GetRequiredService<ICrashReporter>();
try
{
    await host.RunAsync();
}
catch (Microsoft.Extensions.Hosting.HostAbortedException)
{
    throw;
}
catch (Exception ex)
{
    try { crashReporter.Report(CrashSource.HostRun, ex); }
    catch { /* never let crash reporting mask the original failure */ }
    throw;
}

static void ConfigureCommunityDragonClient(IServiceProvider serviceProvider, HttpClient client)
{
    var options = serviceProvider.GetRequiredService<IOptions<CommunityDragonOptions>>().Value;

    // HttpClient.Timeout wraps the whole resilience pipeline, and its 100s default would cut a longer
    // pipeline short with an opaque TaskCanceledException. Sizing it just above the configured total keeps
    // the pipeline the single authority; the handler never raises the total above it.
    client.Timeout = TimeSpan.FromSeconds(options.TotalRequestTimeoutSeconds + 5);
}
