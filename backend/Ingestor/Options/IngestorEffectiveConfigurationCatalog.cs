using Observability.Configuration;

namespace Ingestor.Options;

/// <summary>
/// The Ingestor's half of the effective-configuration allow-list: the pipeline
/// options that decide who gets discovered, scored, harvested, ingested and retained.
///
/// <para>
/// This is the process the admin portal cannot otherwise see into — its options classes
/// live in this assembly, which the Api does not reference — so the Ingestor publishes
/// its own snapshot at boot via <see cref="EffectiveConfigurationServiceCollectionExtensions.AddEffectiveConfigurationPublisher"/>
/// rather than the Api building it live.
/// </para>
/// </summary>
public static class IngestorEffectiveConfigurationCatalog
{
    // Every other section's entry lives on its options class (IIngestorOptions.ConfigurationPage).
    // Declared ahead of Instance: static members initialize in declaration order, and
    // Instance's collection expression below reads it.
    private static EffectiveConfigurationSectionDescriptor RiotRateLimit { get; } = new()
    {
        SectionName = RiotRateLimitOptions.SectionName,
        OptionsType = typeof(RiotRateLimitOptions),
        Title = "Riot rate limiting",
        Description =
            "How outbound Riot API calls are paced against the budget Riot enforces per "
            + "routing value: the limits assumed before Riot advertises its own, whether "
            + "per-endpoint method limits are enforced too, the headroom held back so a "
            + "count we under-tracked does not become a 429, and the shares of each regional "
            + "route reserved for the callers the match-fetch workers must not starve."
    };

    public static EffectiveConfigurationCatalog Instance { get; } = new(
        ProcessName: "Ingestor",
        Sections:
        [
            SharedEffectiveConfigurationSections.MainAnalysis,
            SharedEffectiveConfigurationSections.Database,
            SharedEffectiveConfigurationSections.MongoLogging,
            RiotRateLimit,
            LadderSyncOptions.ConfigurationPage,
            PaceSamplingOptions.ConfigurationPage,
            DiscoveryOptions.ConfigurationPage,
            ScoringOptions.ConfigurationPage,
            HarvestOptions.ConfigurationPage,
            MainActivityOptions.ConfigurationPage,
            MatchIngestionOptions.ConfigurationPage,
            MatchFetchWorkersOptions.ConfigurationPage,
            IngestionBackpressureOptions.ConfigurationPage,
            CoverageOptions.ConfigurationPage,
            IntakeOptions.ConfigurationPage,
            MatchDataRetentionOptions.ConfigurationPage
        ]);
}
