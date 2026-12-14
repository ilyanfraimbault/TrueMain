using System.ComponentModel.DataAnnotations;
using Observability.Configuration;

namespace Ingestor.Options;

public class DiscoveryOptions : IIngestorOptions
{
    public const string SectionName = "Discovery";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(DiscoveryOptions),
        Title = "Discovery",
        Description =
            "How the apex-ladder crawl finds new accounts to track: tiers scraped, how many "
            + "per platform per run, the sliding-window offset that keeps a saturated ladder "
            + "from re-scanning its own top, and the profile-sync freshness below which the "
            + "per-entry summoner-v4 and champion-mastery calls are skipped as redundant."
    };

    /// <summary>
    /// Optional narrowing override of the shared <c>Platforms:Active</c> list. Empty (the default) inherits
    /// <see cref="PlatformScopeOptions.Active"/>; an override must be a subset of it, enforced at startup by
    /// <see cref="PlatformScopeValidator"/>.
    /// </summary>
    public List<string> Platforms { get; set; } = [];

    /// <summary>
    /// Apex ladders to crawl: any of <c>Master</c>, <c>GM</c> (or <c>Grandmaster</c>) and
    /// <c>Challenger</c> — the only tiers league-v4 exposes a dedicated ladder endpoint
    /// for.
    /// <para>
    /// Empty by default, with the shipped value in <c>appsettings.json</c>:
    /// <see cref="Microsoft.Extensions.Configuration.ConfigurationBinder"/> appends bound entries to a list
    /// that already has items, so a hard-coded default here would be silently unioned into any narrower
    /// scope an operator configures. An empty list fails startup validation with an explicit message.
    /// </para>
    /// </summary>
    public List<string> TierScope { get; set; } = [];

    [Range(1, int.MaxValue)]
    public int TopChampionsPerAccount { get; set; } = 10;

    public int MaxLastPlayDays { get; set; } = 10;

    /// <summary>
    /// Ladder entries scanned per platform per run, also the width of the sliding window when
    /// <see cref="SlidingWindowEnabled"/> is on.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MaxAccountsPerPlatformPerRun { get; set; } = 500;

    public int NewAccountsTarget { get; set; } = 50;

    [Range(1, int.MaxValue)]
    public int SaveBatchSize { get; set; } = 50;

    /// <summary>
    /// When true, discovery slides a per-platform window across the ladder over successive runs (persisted
    /// offset cursor) instead of re-scanning the top <see cref="MaxAccountsPerPlatformPerRun"/> entries,
    /// which finds almost no new accounts on a saturated ladder. The offset advances by the window each run
    /// and wraps at the end of the ladder.
    /// </summary>
    public bool SlidingWindowEnabled { get; set; } = true;

    /// <summary>
    /// Minimum gap between ladder discovery runs. When the last completed run is more recent, the run is
    /// skipped so its Riot budget goes to match ingestion: the participant harvest is the primary candidate
    /// source, the ladder crawl a slow exploration arm. <see cref="TimeSpan.Zero"/> (default) runs it every
    /// iteration.
    /// </summary>
    public TimeSpan MinRunInterval { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// How recently an account must have been seen for the crawl to skip the two per-entry Riot calls it
    /// would otherwise make for it.
    /// <para>
    /// Every apex ladder entry carries its PUUID, so the summoner-v4 call only adds cosmetics
    /// (<c>profileIconId</c> / <c>summonerLevel</c> / <c>summonerId</c>). When the account exists and its
    /// <c>LastProfileSyncAtUtc</c> is younger than this, the call is skipped. The same window gates the
    /// champion-mastery call. The crawl's budget belongs to accounts we have never seen.
    /// <see cref="TimeSpan.Zero"/> always calls.
    /// </para>
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "10675199.02:48:05.4775807")]
    public TimeSpan ProfileSyncFreshness { get; set; } = TimeSpan.FromDays(7);
}
