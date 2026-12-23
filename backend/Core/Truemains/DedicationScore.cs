namespace Core.Truemains;

/// <summary>
/// Raw inputs of the truemain score for one (player, champion) pair.
/// </summary>
/// <param name="PlayRate">
/// Share of the player's recent ranked games on the champion (0..1), from
/// <c>main_champion_stats.PlayRate</c>.
/// </param>
/// <param name="MasteryPoints">
/// Riot champion-mastery points: lifetime investment across every queue, independent of how long
/// TrueMain has tracked the account. Null until the mastery is read.
/// </param>
/// <param name="MasteryRank">
/// 1-based rank of the champion in the player's mastery list by points. Null until the mastery is
/// read, or when it has no entry for the champion.
/// </param>
public readonly record struct DedicationInputs(
    double PlayRate,
    long? MasteryPoints,
    int? MasteryRank);

/// <summary>
/// The truemain score plus every component that produced it, so the surface can explain the
/// number instead of asserting it.
/// </summary>
/// <param name="Score">Final score, 0..100, rounded to one decimal.</param>
/// <param name="Commitment">Play-rate component, 0..1.</param>
/// <param name="Mastery">Mastery-points component, 0..1.</param>
/// <param name="MasteryRank">Mastery-rank component, 0..1.</param>
public readonly record struct DedicationBreakdown(
    double Score,
    double Commitment,
    double Mastery,
    double MasteryRank);

/// <summary>
/// How much of a truemain a player is on one champion, 0..100. Shown as the <em>Truemain
/// score</em>; the code keeps its original <c>dedication</c> name.
/// </summary>
/// <remarks>
/// <para>
/// A weighted mean of three monotone 0..1 components answering two questions: does the player
/// give this champion their games now (commitment), and has it been theirs for a long time
/// (mastery points and rank). Nothing depends on how long TrueMain has tracked the account, and
/// inactive mains are excluded upstream by <c>IsActive</c> rather than decayed here.
/// </para>
/// <para>
/// The constants are the calibration surface: <c>docs/dedication-score.md</c> explains each.
/// </para>
/// </remarks>
public static class DedicationScore
{
    /// <summary>Weight of the play-rate component. The dominant signal: a truemain is first of all someone who gives the champion their games.</summary>
    public const double CommitmentWeight = 0.55;

    /// <summary>Weight of the mastery-points component: how long the champion has been theirs.</summary>
    public const double MasteryWeight = 0.30;

    /// <summary>Weight of the mastery-rank component: whether it is the champion they have played most, ever.</summary>
    public const double MasteryRankWeight = 0.15;

    /// <summary>
    /// Default play rate at which commitment reads 0, and the default of
    /// <c>MainAnalysis:PlayRateFloor</c>: below it a champion is not a main at all, so the range
    /// under it is dead scale.
    /// </summary>
    /// <remarks>
    /// Callers that see configuration pass the live floor into <see cref="Compute"/>, so retuning
    /// the classification floor moves the score with it.
    /// </remarks>
    public const double CommitmentFloor = 0.12;

    /// <summary>Mastery points at which the mastery component reads 0.</summary>
    public const long MasteryFloorPoints = 50_000;

    /// <summary>Mastery points at which the mastery component saturates.</summary>
    public const long MasteryTargetPoints = 3_000_000;

    /// <summary>
    /// Scores one (player, champion) pair. Pure: no clock and no I/O.
    /// </summary>
    /// <param name="inputs">The player's measured history on the champion.</param>
    /// <param name="commitmentFloor">
    /// Play rate at which commitment reads 0: the live <c>MainAnalysis:PlayRateFloor</c>, defaulting
    /// to <see cref="CommitmentFloor"/>.
    /// </param>
    public static DedicationBreakdown Compute(DedicationInputs inputs, double commitmentFloor = CommitmentFloor)
    {
        var commitment = Commitment(inputs.PlayRate, commitmentFloor);
        var mastery = Mastery(inputs.MasteryPoints);
        var masteryRank = MasteryRank(inputs.MasteryRank);

        var weighted = (CommitmentWeight * commitment)
                       + (MasteryWeight * mastery)
                       + (MasteryRankWeight * masteryRank);

        // The clamp guards a future re-weighting that drifts off 1. Rounded to one decimal so the number
        // the leaderboard sorts on is the number it prints.
        return new DedicationBreakdown(
            Score: Math.Round(100d * Clamp01(weighted), 1, MidpointRounding.AwayFromZero),
            Commitment: commitment,
            Mastery: mastery,
            MasteryRank: masteryRank);
    }

    /// <summary>Share of the player's games on the champion, rescaled so <paramref name="commitmentFloor"/> reads 0 and a pure one-trick reads 1.</summary>
    public static double Commitment(double playRate, double commitmentFloor = CommitmentFloor)
    {
        if (double.IsNaN(playRate))
        {
            return 0d;
        }

        // A floor outside [0, 1) would invert the rescale or divide by zero. Both hosts range-check the
        // option at startup; this guards a caller passing a raw value.
        if (double.IsNaN(commitmentFloor) || commitmentFloor < 0d || commitmentFloor >= 1d)
        {
            commitmentFloor = CommitmentFloor;
        }

        return Clamp01((playRate - commitmentFloor) / (1d - commitmentFloor));
    }

    /// <summary>
    /// Mastery points on a log scale between <see cref="MasteryFloorPoints"/> (0) and
    /// <see cref="MasteryTargetPoints"/> (1). Unread mastery scores 0; the surface says it is pending
    /// rather than inventing a value.
    /// </summary>
    public static double Mastery(long? masteryPoints)
    {
        if (masteryPoints is not { } points || points <= MasteryFloorPoints)
        {
            return 0d;
        }

        return Clamp01(Math.Log((double)points / MasteryFloorPoints)
                       / Math.Log((double)MasteryTargetPoints / MasteryFloorPoints));
    }

    /// <summary>1 for the player's most-mastered champion, ½ for the second, ⅓ for the third…; 0 when unknown.</summary>
    public static double MasteryRank(int? masteryRank)
        => masteryRank is { } rank && rank >= 1 ? 1d / rank : 0d;

    private static double Clamp01(double value)
        => double.IsNaN(value) ? 0d : Math.Clamp(value, 0d, 1d);
}
