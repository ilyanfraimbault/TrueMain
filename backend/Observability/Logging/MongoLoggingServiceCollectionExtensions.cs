using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Observability.Desktop;
using Observability.Metrics;
using Observability.Ops;

namespace Observability.Logging;

/// <summary>
/// Registration helpers for the MongoDB-backed observability stores, so the API and the Ingestor wire
/// them identically: bind <see cref="MongoLoggingOptions"/>, share one <see cref="MongoLogContext"/> +
/// <see cref="MongoLogChannel"/>, plug the <see cref="MongoLoggerProvider"/> into the logging pipeline,
/// run the draining <see cref="MongoLogSink"/>, expose <see cref="IAuditLog"/>, and wire the Riot API
/// usage metrics (channel, recorder, <see cref="RiotApiMetricsSink"/>, <see cref="IRiotApiUsageQuery"/>).
/// </summary>
public static class MongoLoggingServiceCollectionExtensions
{
    /// <summary>
    /// Adds the MongoDB diagnostic-log sink and the operator-action audit writer.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Root configuration to bind the
    /// <c>MongoLogging</c> section from.</param>
    /// <param name="processName">Optional host identifier stamped onto every
    /// diagnostic record's <c>processName</c> (e.g. "Api", "Ingestor"); overrides
    /// the configured value when provided.</param>
    public static IServiceCollection AddMongoLogging(
        this IServiceCollection services,
        IConfiguration configuration,
        string? processName = null)
    {
        var optionsBuilder = services.AddOptions<MongoLoggingOptions>()
            .Bind(configuration.GetSection(MongoLoggingOptions.SectionName));

        if (processName is not null)
        {
            optionsBuilder.PostConfigure(options => options.ProcessName = processName);
        }

        // One client/database holder and one channel shared by the provider
        // (producer) and the sink (consumer).
        services.TryAddSingleton<MongoLogContext>();
        services.TryAddSingleton<MongoLogChannel>();

        // The audit writer (synchronous insert, never the channel) and the read queries for /ops/logs and
        // /ops/audit-events.
        services.TryAddSingleton<IAuditLog, MongoAuditLog>();
        services.TryAddSingleton<IMongoLogQuery, MongoLogQuery>();
        services.TryAddSingleton<IAuditEventQuery, MongoAuditEventQuery>();

        // Records reported by other processes (the frontends, through the API's POST /internal/logs), written to
        // the same channel as this host's own.
        services.TryAddSingleton<IForwardedLogWriter, ForwardedLogWriter>();

        // Registering the concrete ILoggerProvider via the enumerable plugs it in without disturbing the
        // console/debug providers already present.
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<ILoggerProvider, MongoLoggerProvider>());

        services.AddHostedService<MongoLogSink>();

        // Riot API usage metrics: a separate non-blocking channel + draining sink folding calls into per-minute
        // rollups, the recorder the Ingestor's HTTP handler calls, and the /ops/riot-usage read query.
        // Registered in both hosts like the log sink: a host with no producers just idles.
        services.TryAddSingleton<RiotApiMetricsChannel>();
        services.TryAddSingleton<IRiotApiCallRecorder, RiotApiCallRecorder>();
        services.TryAddSingleton<IRiotApiUsageQuery, RiotApiUsageQuery>();
        services.TryAddSingleton<IRiotQuotaQuery, RiotQuotaQuery>();
        services.AddHostedService<RiotApiMetricsSink>();

        // Daily storage snapshots. No sink and no channel: the Ingestor's snapshot step calls the store directly
        // once per run, and the Api reads it for the admin growth charts. The stats reader measuring Mongo itself
        // also serves the Api's live sizes panel.
        services.TryAddSingleton<IDbStorageSnapshotStore, DbStorageSnapshotStore>();
        services.TryAddSingleton<IMongoStorageStatsReader, MongoStorageStatsReader>();

        // Hourly candidate-stock snapshots, same direct-call shape: the Ingestor writes, the Api reads for the
        // admin candidates panel.
        services.TryAddSingleton<ICandidateStockSnapshotStore, CandidateStockSnapshotStore>();

        // Per-minute rollups of a process's own meter: the Ingestor's meter exporter writes, the Api reads for
        // the admin Riot API tab.
        services.TryAddSingleton<IMeterRollupStore, MeterRollupStore>();

        // Per-minute latency rollups of the Api's ops routes: the Api's flusher writes, its ops query reads.
        services.TryAddSingleton<IRequestLatencyStore, RequestLatencyStore>();

        // The Api's pipeline-health alerter: its state document and the alerts it sent, read by the admin
        // /health page.
        services.TryAddSingleton<IHealthAlertStore, HealthAlertStore>();

        // Recorded process runs (written by ProcessRunRecorder, read by the admin process panels) and the
        // seed-request queue (written by the API, claimed by ManualSeedProcess). Direct-call stores.
        services.TryAddSingleton<IProcessRunStore, ProcessRunStore>();
        services.TryAddSingleton<IExternalProcessRunStore, ExternalProcessRunStore>();
        services.TryAddSingleton<IProcessRunIntervalQuery, ProcessRunIntervalQuery>();
        services.TryAddSingleton<ISeedRequestStore, SeedRequestStore>();

        // Effective-configuration snapshots: written by the Ingestor's boot-time publisher, read by the Api for
        // the admin configuration page.
        services.TryAddSingleton<IEffectiveConfigurationStore, EffectiveConfigurationStore>();

        // Process boots: appended by each host's ProcessBootRecorder, read by the Api for the deploy markers.
        services.TryAddSingleton<IProcessBootStore, ProcessBootStore>();

        // The desktop app's usage and the site's installer downloads: written by the Api, read by the admin page.
        services.TryAddSingleton<IDesktopTelemetryStore, DesktopTelemetryStore>();

        return services;
    }
}
