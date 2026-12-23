using System.ComponentModel.DataAnnotations;
using Observability.Configuration;

namespace Ingestor.Options;

public class LadderSyncOptions : IIngestorOptions
{
    public const string SectionName = "LadderSync";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(LadderSyncOptions),
        Title = "Ladder sync",
        Description =
            "Keeps stored ranks in step with the live ladder by reading the ladder instead of "
            + "one account at a time: which tiers are swept, the per-run and per-day request "
            + "budgets the paginated tiers below Master share, and the cadences that keep the "
            + "sweep and the apex re-read from running on every iteration."
    };

    /// <summary>
    /// Optional narrowing override of the shared <c>Platforms:Active</c> list, with the same contract as
    /// <see cref="DiscoveryOptions.Platforms"/>.
    /// </summary>
    public List<string> Platforms { get; set; } = [];

    /// <summary>
    /// Tiers to keep in sync, in any order — the sweep always walks them highest-first.
    /// <para>
    /// Master, Grandmaster and Challenger are read through their dedicated league-v4 ladder
    /// endpoints: one call returns the whole tier, so they are refreshed on every run and do
    /// not draw on <see cref="MaxRequestsPerRun"/>. Every other tier is only reachable through
    /// the paginated per-division endpoint and is swept incrementally under that budget.
    /// </para>
    /// <para>
    /// Empty by default for the same reason as <see cref="DiscoveryOptions.TierScope"/>:
    /// <c>ConfigurationBinder</c> appends to a non-empty list. The shipped value lives in
    /// <c>appsettings.json</c>; an empty list fails startup validation.
    /// </para>
    /// </summary>
    public List<string> TierScope { get; set; } = [];

    /// <summary>
    /// Ceiling on the paginated calls one run may spend, shared across every platform. The apex
    /// ladders are not counted against it.
    /// <para>
    /// A full Challenger→Emerald pass over several platforms takes thousands of calls, so it is walked a
    /// slice at a time; the cursor resumes where the previous run stopped, so the budget buys sweep rate,
    /// not coverage. 0 disables the paginated sweep and leaves only the apex refresh.
    /// </para>
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MaxRequestsPerRun { get; set; } = 300;

    /// <summary>
    /// Ceiling on the paginated calls spent per UTC day, across every run.
    /// <para>
    /// <see cref="MaxRequestsPerRun"/> alone bounds a run, not a day: the process runs every pipeline
    /// iteration, so its daily cost would grow with loop speed. A run takes the smaller of the per-run cap
    /// and what is left of the day; 0 disables the daily ceiling.
    /// </para>
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MaxRequestsPerDay { get; set; }

    /// <summary>
    /// Minimum interval between two ladder syncs, with the same contract as
    /// <see cref="DiscoveryOptions.MinRunInterval"/>: measured from the last run that did its work;
    /// <see cref="TimeSpan.Zero"/> (default) runs it every iteration.
    /// <para>
    /// A ladder moves slowly; re-reading it every iteration ties the process to one platform host's rate
    /// limit for time the fetch lane would otherwise spend ingesting matches.
    /// </para>
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "10675199.02:48:05.4775807")]
    public TimeSpan MinRunInterval { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Minimum interval between two full re-reads of the apex ladders. The Riot cost is negligible, but a
    /// full Master tier is a large join against <c>riot_accounts</c> for few changes. Measured from the last
    /// run that refreshed them; <see cref="TimeSpan.Zero"/> (default) refreshes them every run.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "10675199.02:48:05.4775807")]
    public TimeSpan ApexRefreshInterval { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Ladder entries buffered before joining them against <c>riot_accounts</c> and writing the snapshots,
    /// so the join runs once per several pages instead of once per page.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int SaveBatchSize { get; set; } = 2000;
}
