using System.ComponentModel.DataAnnotations;
using Core.Lol.Map;
using Observability.Configuration;

namespace Ingestor.Options;

/// <summary>
/// Options for the participant harvest: turning orphan <c>match_participants</c> rows into
/// <see cref="Data.Entities.MainCandidate"/>s at near-zero Riot API cost.
/// </summary>
public class HarvestOptions : IIngestorOptions
{
    public const string SectionName = "Harvest";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(HarvestOptions),
        Title = "Harvest",
        Description =
            "Turns orphan match_participants rows into candidates at near-zero Riot API "
            + "cost: the observed-games floor, and the per-run budget split between new "
            + "pairs and refreshes of pairs already tracked."
    };

    /// <summary>
    /// Optional narrowing override of the shared <c>Platforms:Active</c> list. Empty (the default)
    /// inherits <see cref="PlatformScopeOptions.Active"/>. An override must be a subset of the shared list
    /// and of <c>MatchIngestion:Platforms</c> (the harvest only sees matches we ingest); both are enforced
    /// at startup by <see cref="PlatformScopeValidator"/>.
    /// </summary>
    public List<string> Platforms { get; set; } = [];

    /// <summary>Queue to aggregate over. Defaults to ranked solo, the main-detection queue.</summary>
    [Range(1, int.MaxValue)]
    public int QueueId { get; set; } = (int)LolQueueId.RankedSoloDuo;

    /// <summary>
    /// Anti-noise / anti-explosion gate: only emit a candidate for a (puuid, champion)
    /// with at least this many observed games. A single observed game is not signal.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MinObservedGames { get; set; } = 5;

    /// <summary>
    /// Upper bound on harvested rows processed per run. Split across platforms by coverage deficit, then
    /// between new (puuid, champion) pairs and refreshes of existing candidates by
    /// <see cref="NewCandidateShare"/>, so neither one region nor the already-known players can take the
    /// whole budget. The shortfall is reported on the <c>HarvestBudgetExhausted</c> ops event.
    ///
    /// Also the per-class, per-platform fetch cap, so a run materialises up to
    /// <c>platforms x 2 x MaxCandidatesPerRun</c> rows in memory.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MaxCandidatesPerRun { get; set; } = 5000;

    /// <summary>
    /// Share of <see cref="MaxCandidatesPerRun"/> reserved for (puuid, champion) pairs with no candidate
    /// yet, between 0 and 1. Without it, once the pool outgrows the cap every slot goes to the
    /// most-observed players, all already candidates, and a pair that just crossed
    /// <see cref="MinObservedGames"/> is never harvested.
    ///
    /// A floor, not a partition: whatever one class cannot fill spills to the other. <c>0</c> serves
    /// refreshes first and <c>1</c> new pairs first; no value disables a class.
    /// </summary>
    [Range(0d, 1d)]
    public double NewCandidateShare { get; set; } = 0.5;

    /// <summary>
    /// Only aggregate participant rows from matches started within this many days. Bounds the scan
    /// explicitly rather than relying on retention having deleted older rows; should roughly cover the
    /// retained window. <c>0</c> disables the date filter.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int LookbackDays { get; set; } = 30;

    /// <summary>Pending changes flushed to the DB per batch while upserting.</summary>
    [Range(1, int.MaxValue)]
    public int SaveBatchSize { get; set; } = 200;

    /// <summary>
    /// Minimum interval between two harvests, with the same contract as
    /// <see cref="DiscoveryOptions.MinRunInterval"/>: measured from the last run that actually did its
    /// work; <see cref="TimeSpan.Zero"/> (default) runs it every iteration.
    /// <para>
    /// The harvest makes no Riot call, so no rate limit paces it: its cost is the orphan scan, a
    /// per-platform <c>GROUP BY</c> over every untracked participant row in <see cref="LookbackDays"/>,
    /// while new pairs only trickle in.
    /// </para>
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "10675199.02:48:05.4775807")]
    public TimeSpan MinRunInterval { get; set; } = TimeSpan.Zero;
}
