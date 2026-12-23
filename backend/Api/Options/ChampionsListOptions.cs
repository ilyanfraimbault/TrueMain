using System.ComponentModel.DataAnnotations;
using Observability.Configuration;
using TrueMain.Configuration;
using TrueMain.Services.Truemains.PlayerChampions;

namespace TrueMain.Options;

/// <summary>
/// Quality thresholds for the champion reads, bound from <c>ChampionsList:*</c> so they can be
/// tuned without a redeploy.
/// </summary>
public sealed class ChampionsListOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "ChampionsList";

    static string IApiOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(ChampionsListOptions),
        Title = "Champion thresholds",
        Description =
            "Every sample floor the public champion surfaces judge against: the games a "
            + "(champion, lane) line needs to be listed and ranked, the separate and higher "
            + "floor a build slice needs before its distribution is called a usable sample, "
            + "and the matchup/synergy floors. The two games floors are deliberately different "
            + "numbers, which is most of the reason this section is worth showing."
    };

    /// <summary>
    /// Minimum games a <c>(champion, lane)</c> line needs before it earns a tier and a spot in the
    /// list. Without a floor, one-game off-role flukes top the tier percentiles and collapse the S→D
    /// scale. Lines below it are dropped from the payload and the ranking. Set to 0 to disable.
    /// </summary>
    public int MinSampleGames { get; set; } = 10;

    /// <summary>
    /// Minimum games a build slice needs before the build panel treats it as a usable sample
    /// (<c>ChampionResponse.MinSampleMet</c>). Below it the panel still renders every build, flagged
    /// low-confidence: it guards the wording, not the data.
    /// <para>
    /// Higher than <see cref="MinSampleGames"/> and a separate key: that floor decides whether a line
    /// is ranked at all, this one whether a distribution within a line is worth stating, and a
    /// distribution splits its games across several builds. Set to 0 to always report the sample as met.
    /// </para>
    /// </summary>
    public int MinBuildSampleGames { get; set; } = 20;

    /// <summary>
    /// How many <c>(champion, lane)</c> lines past <see cref="MinSampleGames"/> a patch must hold
    /// before the patch-less public reads default to it. Under this bar the reads walk back to the
    /// newest patch that clears it, so a new patch with a handful of one-game lines does not empty
    /// the directory and the tier list on patch day.
    /// <para>
    /// Counted in lines rather than games because lines past the floor are what the directory
    /// renders. Set to 0 to serve the newest patch with any data.
    /// </para>
    /// </summary>
    public int MinServablePatchLines { get; set; } = 50;

    /// <summary>
    /// Games a champion's lane must hold on a patch before its public page, opened without a
    /// <c>patch</c>, defaults to it. Under this bar the page serves the newest patch that clears it,
    /// or that holds at least half the games of the champion's busiest patch, so a champion that never
    /// reaches the bar still moves on mid-patch.
    /// <para>
    /// <see cref="MinServablePatchLines"/> does not cover this: it is site-wide, and clears while most
    /// champion pages are still too thin for a full build tree. The bar holds back a patch that is
    /// still filling, not a little-played champion. Explicit patches ignore it, and the thin patch
    /// stays selectable. Set to 0 to default to the newest patch with any games.
    /// </para>
    /// </summary>
    public int MinDefaultPatchGames { get; set; } = 500;

    /// <summary>
    /// Most <c>(champion, lane)</c> lines one champion may contribute to the directory and the tier
    /// list, keeping its most-played lanes. Two because a champion has at most one main lane and one
    /// real secondary; the lines beyond carry a small share of the games. Lines beyond the cap are
    /// dropped from the payload and the tier percentiles, so a lane's peer group is the champions
    /// genuinely played there. Set to 0 to disable the cap.
    /// </summary>
    public int MaxLanesPerChampion { get; set; } = 2;

    /// <summary>
    /// Share of a champion's own games a secondary lane must carry to count as one of its dominant
    /// positions (the read model's <c>LanePlayRate</c>). The cap alone would keep off-role picks
    /// beside real duals.
    /// <para>
    /// A champion's most-played lane is always kept whatever its share, so a five-lane flex still
    /// appears once. Set to 0 to keep every lane up to the cap.
    /// </para>
    /// </summary>
    public double MinSecondaryLanePlayRate { get; set; } = 0.10;

    /// <summary>
    /// Absolute minimum games a lane matchup needs before the matchup leaderboard includes it: below
    /// it a single lucky game reads as a 100% matchup. Set to 0 to disable.
    /// <para>
    /// This only protects thin champions; on a heavily played one it is far too permissive. The
    /// share-based <see cref="MinMatchupPlayRate"/> scales with volume, and the effective floor is
    /// the larger of the two.
    /// </para>
    /// </summary>
    public int MinMatchupGames { get; set; } = 10;

    /// <summary>
    /// Minimum share of the champion's total matchup games in the same scope a single opponent must
    /// hold to appear on the matchup leaderboard. The effective floor is
    /// <c>max(MinMatchupGames, MinMatchupPlayRate × total)</c>, so it tracks how much the champion is
    /// played. On a thin champion it sits below the absolute floor and is inert, so no champion ends
    /// up with an empty panel for being unpopular.
    /// <para>
    /// The single-opponent search ignores it, like the absolute floor. Set to 0 to disable.
    /// </para>
    /// </summary>
    public double MinMatchupPlayRate { get; set; } = 0.005;

    /// <summary>
    /// Minimum decided lanes (won or lost past the gold threshold at 15 minutes) behind the lane win
    /// rate before the matchup endpoints report it; below it the lane rate is null.
    /// <para>
    /// A separate floor because it is a separate sample: only part of the games played are decided
    /// lanes, and the games floors above would let a confident lane rate rest on a handful of them.
    /// Set to 0 to report every non-empty lane sample.
    /// </para>
    /// </summary>
    public int MinDecidedLaneGames { get; set; } = 10;

    /// <summary>
    /// Preferred minimum games a player needs on a champion (at one patch and position) on the
    /// player-scoped champion page. The builds read picks the most recent patch clearing it, so a
    /// thin newest patch does not shadow a meaningful earlier one; a preference only, so a champion
    /// the player has played still renders a low-confidence build rather than a 404. The performance
    /// panel suppresses its averages below the same floor, so the page never names a build off a
    /// sample too thin to grade. Must be between 1 and the performance window
    /// (<c>PlayerChampionPerformanceQueryService.Window</c>), or the panel could never publish an average.
    /// </summary>
    public int MinPlayerBuildGames { get; set; } = 5;

    /// <summary>
    /// Minimum games each side of the account-vs-mains comparison needs before the head-to-head is
    /// flagged comparable. Both columns are player-scoped slices, so <see cref="MinSampleGames"/>
    /// would empty almost every comparison. Both columns are still returned below it, with a status
    /// saying so. Set to 0 to disable; a side with no games is never comparable.
    /// </summary>
    public int MinComparisonGames { get; set; } = 5;

    /// <summary>
    /// Minimum games a (champion, partner) pairing needs before the synergies panel shows it. Higher
    /// than <see cref="MinMatchupGames"/> on purpose: synergy is a difference between two rates, so
    /// its sampling error is the sum of theirs. Set to 0 to disable.
    /// </summary>
    public int MinSynergyGames { get; set; } = 20;

    /// <summary>
    /// Minimum share of the champion's own games a pairing must appear in before the synergies panel
    /// shows it, like <see cref="MinMatchupPlayRate"/>: an absolute floor alone lets the ranking fill
    /// with pairings that happened a handful of times. The effective floor is
    /// <c>max(MinSynergyGames, MinSynergyPlayRate × the champion's games)</c>. Twice the matchup share,
    /// for the same reason <see cref="MinSynergyGames"/> sits above <see cref="MinMatchupGames"/>.
    /// </summary>
    public double MinSynergyPlayRate { get; set; } = 0.01;

    /// <summary>
    /// Minimum share of a partner champion's own teammate games, in the same scope, that must sit on
    /// the lane a pairing is offered at. Below it the pairing is a role-detection artefact rather than
    /// a duo anybody can pick, and is dropped whatever its volume.
    /// <para>
    /// <see cref="MinSecondaryLanePlayRate"/>'s idea applied to the partner side, with its own
    /// denominator. Not a replacement for <see cref="MinSynergyPlayRate"/>: one catches rare
    /// pairings, the other impossible ones. Set to 0 to disable.
    /// </para>
    /// </summary>
    public double MinSynergyPartnerLanePlayRate { get; set; } = 0.10;

    /// <summary>
    /// Minimum games a trio (champion, chosen partner, third pick) needs before it is offered as a
    /// completion. Lower than <see cref="MinSynergyGames"/>: a trio's sample is a subset of its duo's,
    /// so the pair floor would leave almost every duo with no third pick. Set to 0 to disable.
    /// </summary>
    public int MinSynergyTrioGames { get; set; } = 12;

    /// <summary>
    /// Minimum games a champion's marginal win rate must rest on before it feeds an expected win rate.
    /// Synergy is measured against that baseline, so a noisy one produces a confidently wrong number.
    /// Entries whose partner baseline is below it are dropped, and a champion whose own baseline is
    /// below it yields an empty list. Set to 0 to disable.
    /// </summary>
    public int MinSynergyBaselineGames { get; set; } = 50;

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
        => ValidateGameFloors().Concat(ValidateShares());

    private IEnumerable<ValidationResult> ValidateGameFloors()
    {
        if (MinSampleGames < 0)
        {
            yield return new ValidationResult("ChampionsList:MinSampleGames must be >= 0.");
        }

        if (MinBuildSampleGames < 0)
        {
            yield return new ValidationResult("ChampionsList:MinBuildSampleGames must be >= 0.");
        }

        if (MinServablePatchLines < 0)
        {
            yield return new ValidationResult("ChampionsList:MinServablePatchLines must be >= 0.");
        }

        if (MinDefaultPatchGames < 0)
        {
            yield return new ValidationResult("ChampionsList:MinDefaultPatchGames must be >= 0.");
        }

        if (MinMatchupGames < 0)
        {
            yield return new ValidationResult("ChampionsList:MinMatchupGames must be >= 0.");
        }

        if (MinDecidedLaneGames < 0)
        {
            yield return new ValidationResult("ChampionsList:MinDecidedLaneGames must be >= 0.");
        }

        if (MinPlayerBuildGames is < 1 or > PlayerChampionPerformanceQueryService.Window)
        {
            yield return new ValidationResult($"ChampionsList:MinPlayerBuildGames must be in [1, {PlayerChampionPerformanceQueryService.Window}].");
        }

        if (MaxLanesPerChampion < 0)
        {
            yield return new ValidationResult("ChampionsList:MaxLanesPerChampion must be >= 0.");
        }
    }

    private IEnumerable<ValidationResult> ValidateShares()
    {
        // A share: 1 would demand a single opponent account for every game the champion played.
        if (MinMatchupPlayRate is < 0d or >= 1d)
        {
            yield return new ValidationResult("ChampionsList:MinMatchupPlayRate must be in [0, 1).");
        }

        // A share: 1 would demand a pairing present in every game the champion played.
        if (MinSynergyPlayRate is < 0d or >= 1d)
        {
            yield return new ValidationResult("ChampionsList:MinSynergyPlayRate must be in [0, 1).");
        }

        // A share where 1 is meaningful: SynergyBaselineSet.IsRealLane is exactly 1 for a mono-lane champion.
        if (MinSynergyPartnerLanePlayRate is < 0d or > 1d)
        {
            yield return new ValidationResult("ChampionsList:MinSynergyPartnerLanePlayRate must be in [0, 1].");
        }

        if (MinSecondaryLanePlayRate is < 0 or > 1)
        {
            yield return new ValidationResult("ChampionsList:MinSecondaryLanePlayRate must be a share between 0 and 1.");
        }
    }
}
