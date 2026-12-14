namespace Core.Lol.Synergy;

/// <summary>
/// The champion-synergy metric: how much better or worse a group of champions does together than
/// the sum of its parts.
/// </summary>
/// <remarks>
/// <para>
/// Not the raw pair win rate, which just re-ranks the tier list (two strong champions win together
/// because they are strong). Synergy is <c>observed − expected</c>, expected built from each
/// champion's marginal win rate.
/// </para>
/// <para>
/// Expected is combined in log-odds, not by adding rates: summed rates are unbounded, log-odds
/// addition is the natural scale for independent contributions to a binary outcome and stays in
/// (0, 1). <c>logit(expected) = logit(self) + Σ (logit(ally_i) − logit(cohort))</c>.
/// </para>
/// <para>
/// The intercept matters: <c>self</c> is measured on truemains on their signature champion, above
/// 50%, while an ally rate sits near the cohort mean. Without subtracting the cohort, each
/// teammate would shift the expectation by a constant and every synergy would come out negative.
/// </para>
/// </remarks>
public static class SynergyMath
{
    /// <summary>
    /// Win rates are clamped into this open interval before log-odds: a sample above the games floor
    /// can still be 100% wins, whose log-odds is infinite.
    /// </summary>
    private const double MinRate = 1e-3;

    private const double MaxRate = 1 - MinRate;

    /// <summary>
    /// Expected win rate of one tracked player (<paramref name="selfWinRate"/>) plus allies, each
    /// described by the win rate of games where that champion was on a tracked player's team.
    /// </summary>
    /// <param name="selfWinRate">Marginal win rate of the tracked side, in [0, 1].</param>
    /// <param name="allyWinRates">
    /// Marginal ally win rates, one per teammate. Empty means the tracked side's own rate.
    /// </param>
    /// <param name="cohortWinRate">
    /// Win rate of the cohort the other arguments were measured over: the intercept of each ally term.
    /// </param>
    /// <returns>The expected win rate, strictly inside (0, 1).</returns>
    public static double ExpectedWinRate(
        double selfWinRate,
        ReadOnlySpan<double> allyWinRates,
        double cohortWinRate)
    {
        var cohortLogOdds = Logit(cohortWinRate);
        var logOdds = Logit(selfWinRate);

        foreach (var allyWinRate in allyWinRates)
        {
            logOdds += Logit(allyWinRate) - cohortLogOdds;
        }

        return Sigmoid(logOdds);
    }

    /// <summary>
    /// The signed synergy of a group, on the win-rate scale: +0.03 reads as three points better than
    /// expected.
    /// </summary>
    /// <param name="observedWinRate">Win rate actually recorded for the group.</param>
    /// <param name="selfWinRate">Marginal win rate of the tracked side.</param>
    /// <param name="allyWinRates">Marginal ally win rates, one per teammate.</param>
    /// <param name="cohortWinRate">Cohort win rate used as the intercept.</param>
    /// <returns><paramref name="observedWinRate"/> minus the expected win rate.</returns>
    public static double Synergy(
        double observedWinRate,
        double selfWinRate,
        ReadOnlySpan<double> allyWinRates,
        double cohortWinRate)
        => observedWinRate - ExpectedWinRate(selfWinRate, allyWinRates, cohortWinRate);

    private static double Logit(double rate)
    {
        var clamped = Math.Clamp(rate, MinRate, MaxRate);
        return Math.Log(clamped / (1 - clamped));
    }

    private static double Sigmoid(double logOdds) => 1 / (1 + Math.Exp(-logOdds));
}
