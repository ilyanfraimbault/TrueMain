using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// Blend weights for <see cref="Services.Champions.Directory.ChampionTierCalculator"/>'s S to D
/// scoring, bound from <c>ChampionTier:*</c>.
/// <para>
/// <see cref="PickRateWeight"/> + <see cref="BanRateWeight"/> + <see cref="WinRateWeight"/> must sum
/// to <c>1</c> (enforced at startup): each metric is percentile-ranked into <c>[0, 1]</c> before
/// weighting, so the score, renormalized or not, only stays within <c>[0, 1]</c> when the weights
/// sum to <c>1</c>.
/// </para>
/// </summary>
public sealed class ChampionTierOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "ChampionTier";

    static string IApiOptions.Section => SectionName;

    /// <summary>
    /// Weight applied to a row's lane-percentile pick rate. The dominant term: pick rate is what the
    /// population actually plays, and unlike win rate it needs no sample-size correction.
    /// </summary>
    public double PickRateWeight { get; set; } = 0.45;

    /// <summary>
    /// Weight applied to a row's lane-percentile ban rate: a champion removed before it is played is a
    /// presence signal at least as strong as pick rate. Renormalized away (its share folded
    /// proportionally into <see cref="PickRateWeight"/> and <see cref="WinRateWeight"/>) for a patch
    /// with no ban data.
    /// </summary>
    public double BanRateWeight { get; set; } = 0.30;

    /// <summary>
    /// Weight applied to a row's lane-percentile, bayesian-shrunk win rate. Non-zero, since win rate
    /// still answers "does it win", but not dominant: a handful of games swings it far more than pick
    /// or ban share. See <see cref="WinRateShrinkageGames"/>.
    /// </summary>
    public double WinRateWeight { get; set; } = 0.25;

    /// <summary>
    /// Bayesian shrinkage constant <c>K</c> for win rate: <c>wrAdj = (wins + K * prior) / (games + K)</c>,
    /// where <c>prior</c> is the field-wide win rate of the rows being tiered. A row with far fewer than
    /// <c>K</c> games is pulled hard toward the prior, one with far more barely moves: this is what keeps
    /// micro-sample rows from fluking into S tier. Well above <c>ChampionsList:MinSampleGames</c>, so it
    /// still shrinks the noisy band just above that floor.
    /// </summary>
    public int WinRateShrinkageGames { get; set; } = 100;

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (PickRateWeight < 0)
        {
            yield return new ValidationResult("ChampionTier:PickRateWeight must be >= 0.");
        }

        if (BanRateWeight < 0)
        {
            yield return new ValidationResult("ChampionTier:BanRateWeight must be >= 0.");
        }

        if (WinRateWeight < 0)
        {
            yield return new ValidationResult("ChampionTier:WinRateWeight must be >= 0.");
        }

        // Must sum to 1 (not just "> 0"): TierScore is documented as a [0,1] blend of
        // percentile-ranked metrics, and the no-ban-data renormalization path
        // (ChampionTierCalculator.ResolveWeights) only preserves that bound if the weights start at 1.
        if (Math.Abs(PickRateWeight + BanRateWeight + WinRateWeight - 1.0) >= 1e-9)
        {
            yield return new ValidationResult("ChampionTier: PickRateWeight + BanRateWeight + WinRateWeight must sum to 1.");
        }

        if (WinRateShrinkageGames < 0)
        {
            yield return new ValidationResult("ChampionTier:WinRateShrinkageGames must be >= 0.");
        }
    }
}
