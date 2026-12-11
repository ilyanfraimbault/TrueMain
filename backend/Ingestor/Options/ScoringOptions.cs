using System.ComponentModel.DataAnnotations;
using Data.Configuration;

namespace Ingestor.Options;

public class ScoringOptions : IIngestorOptions
{
    public const string SectionName = "Scoring";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page (#1034).</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(ScoringOptions),
        Title = "Scoring",
        Description =
            "Ranks discovered candidates for the match-ingestion queue: the recency/rank/"
            + "points/scarcity weight blend, and the batch size a scoring pass processes."
    };

    [Range(1, int.MaxValue)]
    public int TopNPerPlatform { get; set; } = 200;

    public int MaxLastPlayDays { get; set; } = 10;

    [Range(1, int.MaxValue)]
    public int TopChampionsPerAccount { get; set; } = 10;

    [Range(1, int.MaxValue)]
    public int BatchSize { get; set; } = 5000;

    /// <summary>
    /// Upper bound on candidates scored in a single run, so a large <c>New</c> backlog is
    /// spread across scheduled runs instead of monopolising one pipeline pass. Harvest can
    /// insert thousands of candidates per run and resets refreshed <c>Scored</c> candidates
    /// back to <c>New</c>, so the backlog is refilled every cycle.
    /// 0 means no cap (drain every new candidate in one run) and is the shipped default, so
    /// nothing changes until the key is set — the same convention as the aggregation folds'
    /// <c>MaxMatchesPerRun</c>.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MaxCandidatesPerRun { get; set; }

    [Range(0d, double.MaxValue)]
    public double RecencyWeight { get; set; } = 0.65;

    [Range(0d, double.MaxValue)]
    public double RankWeight { get; set; } = 0.20;

    [Range(0d, double.MaxValue)]
    public double PointsWeight { get; set; } = 0.15;

    /// <summary>
    /// Weight of the per-champion scarcity term in candidate scoring. Pulls candidates
    /// maining under-covered champions up the ranking so they cross the top-N ingestion
    /// queue, without changing the IsMain definition. Set to 0 to disable the bonus.
    /// </summary>
    [Range(0d, double.MaxValue)]
    public double ScarcityWeight { get; set; } = 0.25;

    /// <summary>
    /// Log10 normalizer for the observed-games merit of harvested candidates (#485),
    /// which have no mastery rank/points. With the default 1.5, ~30 observed games
    /// reaches a full merit score and the harvest threshold of 5 games scores ~0.5.
    /// Harvested candidates reuse the combined rank+points weight as their merit weight,
    /// so they stay on the same 0-100 scale as ladder candidates in the top-N.
    /// </summary>
    [Range(0d, double.MaxValue, MinimumIsExclusive = true)]
    public double HarvestObservedGamesLogNormalizer { get; set; } = 1.5;

    /// <summary>
    /// Log10 normalizer for the champion-points merit of ladder candidates. Log10(1 000 000) ≈ 6,
    /// so the default 6.0 makes roughly a million mastery points a full merit score of 1.0.
    /// <para>
    /// An option rather than a constant so it matches its twin
    /// <see cref="HarvestObservedGamesLogNormalizer"/>: the two normalizers sit on the same
    /// scorer, on the same 0-100 scale, and there is no reason one of them should be tunable
    /// without a redeploy while the other is not.
    /// </para>
    /// </summary>
    [Range(0d, double.MaxValue, MinimumIsExclusive = true)]
    public double ChampionPointsLogNormalizer { get; set; } = 6.0;
}
