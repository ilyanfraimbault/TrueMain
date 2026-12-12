using System.ComponentModel.DataAnnotations;
using Core.Lol.Map;
using Data.Configuration;

namespace Ingestor.Options;

/// <summary>
/// Options for the participant harvest (#485): turning orphan
/// <c>match_participants</c> rows into <see cref="Data.Entities.MainCandidate"/>s
/// at near-zero Riot API cost.
/// </summary>
public class HarvestOptions : IIngestorOptions
{
    public const string SectionName = "Harvest";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page (#1034).</summary>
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
    /// Optional narrowing override of the shared <c>Platforms:Active</c> list (#496). Left empty
    /// — the default — the harvest inherits <see cref="PlatformScopeOptions.Active"/>, so a region
    /// is added in one place instead of three. An override must be a subset of the shared list
    /// <em>and</em> of <c>MatchIngestion:Platforms</c> (the harvest can only see matches we
    /// ingest); both are enforced at startup by <see cref="PlatformScopeValidator"/>.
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
    /// Upper bound on harvested rows processed per run, to cap scan/work. Split between
    /// brand-new (puuid, champion) pairs and refreshes of existing harvest candidates by
    /// <see cref="NewCandidateShare"/> (#495), so a saturated pool cannot spend the whole
    /// budget re-reading the players it already knows.
    ///
    /// Split across platforms by coverage deficit before the class split (#1150). It used to
    /// be one cross-platform ordering, which a high-traffic region consumed almost entirely:
    /// observed games come from the matches we already ingested, so the densest observations
    /// are always the region we ingest most, and the harvest could only reproduce the mix that
    /// produced it. The per-platform outcome is still reported on the
    /// <c>HarvestBudgetExhausted</c> ops event.
    ///
    /// Raising this also raises the transient heap a run holds: it is the per-class,
    /// per-platform fetch cap too, so a run materialises up to
    /// <c>platforms x 2 x MaxCandidatesPerRun</c> rows (~8 MB at the defaults; see
    /// <c>ParticipantHarvestService.HarvestAsync</c> for the arithmetic).
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MaxCandidatesPerRun { get; set; } = 5000;

    /// <summary>
    /// Share of <see cref="MaxCandidatesPerRun"/> reserved for (puuid, champion) pairs that
    /// have no candidate yet, between 0 and 1. Without a reservation the run orders the whole
    /// eligible pool by observed games and cuts at the cap, which — once the pool outgrows the
    /// cap — permanently hands every slot to the most-observed players, all of them already
    /// candidates: a pair that just crossed <see cref="MinObservedGames"/> would never be
    /// harvested (#495).
    ///
    /// The reservation is a floor, not a partition: whatever one class cannot fill spills to
    /// the other, so a run always uses its full budget. The extremes are priorities, not
    /// filters — <c>0</c> serves refreshes first (the pre-#495 order) and <c>1</c> serves new
    /// pairs first, but in both cases the class served second still takes whatever budget the
    /// first one left unused. No value of this share disables a class: with <c>1</c>, a run
    /// whose new pairs do not fill the budget still spends the remainder on refreshes.
    /// </summary>
    [Range(0d, 1d)]
    public double NewCandidateShare { get; set; } = 0.5;

    /// <summary>
    /// Only aggregate participant rows from matches started within this many days. Bounds the
    /// scan explicitly rather than relying on <c>MatchDataRetention</c> having physically
    /// deleted older rows, and focuses the harvest on currently-active players. Should roughly
    /// cover the retained window (~2 patches). <c>0</c> disables the date filter (scan all).
    /// </summary>
    [Range(0, int.MaxValue)]
    public int LookbackDays { get; set; } = 30;

    /// <summary>Pending changes flushed to the DB per batch while upserting.</summary>
    [Range(1, int.MaxValue)]
    public int SaveBatchSize { get; set; } = 200;

    /// <summary>
    /// Minimum interval between two harvests (#2261), with the same contract as
    /// <see cref="DiscoveryOptions.MinRunInterval"/>: measured from the last run that actually
    /// did its work, and <see cref="TimeSpan.Zero"/> (default) runs it every iteration.
    /// <para>
    /// The harvest makes no Riot call, so no rate limit paces it — its cost is the orphan scan,
    /// a per-platform <c>GROUP BY</c> over every untracked participant row in
    /// <see cref="LookbackDays"/>. Under the one-minute FetchWorkers maintenance pass (#2214)
    /// that scan reran every few minutes against Postgres, while new pairs only trickle in: a
    /// run every interval still takes all of them within the new-pair budget.
    /// </para>
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "10675199.02:48:05.4775807")]
    public TimeSpan MinRunInterval { get; set; } = TimeSpan.Zero;
}
