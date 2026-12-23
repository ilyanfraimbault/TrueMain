using System.ComponentModel.DataAnnotations;
using Observability.Configuration;

namespace Ingestor.Options;

public class MatchIngestionOptions : IIngestorOptions
{
    public const string SectionName = "MatchIngestion";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(MatchIngestionOptions),
        Title = "Match ingestion",
        Description =
            "Claims and fetches match-v5 data for queued candidates: batch sizes, fetch "
            + "concurrency, the claim lease, and the share of each batch reserved for "
            + "established mains over freshly queued candidates."
    };

    [Range(1, int.MaxValue)]
    public int BatchSize { get; set; } = 50;

    [Range(1, 100)]
    public int MatchesPerAccount { get; set; } = 20;

    [Range(1, int.MaxValue)]
    public int SaveBatchSizeMatches { get; set; } = 10;

    [Range(1, int.MaxValue)]
    public int MaxMatchFetchConcurrency { get; set; } = 4;

    [Range(1, int.MaxValue)]
    public int ClaimLeaseMinutes { get; set; } = 30;

    /// <summary>
    /// Share of each claim batch reserved for accounts that are already active established mains, the
    /// remainder going to freshly <c>Queued</c> candidates (0-1). Past
    /// <c>Coverage:TargetMainsPerChampion</c>, more games from tracked mains is worth more than more distinct
    /// mains per champion.
    ///
    /// A floor, not a partition: whatever one class cannot fill spills to the other, so a run always uses its
    /// full batch (same semantics as <c>Harvest:NewCandidateShare</c>). <c>0</c> means a single oldest-first
    /// queue.
    ///
    /// <para>
    /// This is the <em>midpoint</em> of the adaptive range, not the share the claim applies:
    /// <c>IntakeCapacity.AdaptiveEstablishedMainShare</c> returns exactly this value at a coverage deficit of
    /// 0.5 and swings by <c>Intake:EstablishedMainShareSwing</c> either side of it.
    /// </para>
    /// </summary>
    [Range(0d, 1d)]
    public double EstablishedMainShare { get; set; } = 0.6;

    /// <summary>
    /// Optional narrowing override of the shared <c>Platforms:Active</c> list. Left empty
    /// — the default — match ingestion inherits <see cref="PlatformScopeOptions.Active"/>, so a
    /// region is added in one place instead of three. An override must be a subset of the shared
    /// list; that is enforced at startup by <see cref="PlatformScopeValidator"/>.
    /// </summary>
    public List<string> Platforms { get; set; } = [];
}
