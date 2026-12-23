using TrueMain.Options;

namespace TrueMain.Services.Champions.Directory;

/// <summary>
/// Assigns a performance tier (S / A / B / C / D) to every <c>(champion, position)</c> row of one
/// patch's directory, and the blended score that ranks rows within a tier.
/// </summary>
/// <remarks>
/// <para>
/// The score weights pick rate highest, ban rate second and a shrunk win rate third (weights in
/// <see cref="ChampionTierOptions"/>): a tier list reads as what the population plays and bans,
/// and pick and ban rates are population-scale signals a few games barely move.
/// </para>
/// <para>
/// Win-rate shrinkage, <c>(wins + K * prior) / (games + K)</c>, pulls a thin row toward the
/// field's win rate, so a small-sample fluke stays out of S-tier; reweighting alone does not.
/// </para>
/// <para>
/// Each metric becomes a rank-percentile within its lane before blending: percentiles resist one
/// outlier crushing the others (min-max does not), and lane sizes differ, so raw support pick
/// rates are not comparable to mid ones.
/// </para>
/// <para>
/// When no row carries a ban rate (patches from before ban ingestion), the ban term is dropped
/// and its weight folded into pick and win rate, never scored as 0%. The choice is all-or-nothing
/// per call, so a tier list is never a different formula for a few rows.
/// </para>
/// <para>
/// Buckets are percentile slices of the ranked rows rather than absolute cutoffs, which drift
/// between metas: a pyramid of 10% S, 20% A, 35% B, 25% C, 10% D. Ties resolve by input order,
/// which the summaries query already makes deterministic.
/// </para>
/// </remarks>
internal static class ChampionTierCalculator
{
    // Cumulative share of rows, from the top, at which each tier ends; D is the remainder, so the
    // buckets tile [0, 1).
    private const double STierMaxPercentile = 0.10;
    private const double ATierMaxPercentile = 0.30;
    private const double BTierMaxPercentile = 0.65;
    private const double CTierMaxPercentile = 0.90;

    public const string TierS = "S";
    public const string TierA = "A";
    public const string TierB = "B";
    public const string TierC = "C";
    public const string TierD = "D";

    /// <summary>
    /// Strongest-first display order, shared so the tier list and the overview cannot drift.
    /// </summary>
    public static readonly string[] TierOrder = [TierS, TierA, TierB, TierC, TierD];

    /// <summary>
    /// A tier letter's place in <see cref="TierOrder"/>. An unknown letter ranks after D rather than
    /// throwing, so a sort puts it last.
    /// </summary>
    public static int TierRank(string tier)
    {
        var index = Array.IndexOf(TierOrder, tier);
        return index < 0 ? TierOrder.Length : index;
    }

    /// <summary>
    /// One row's inputs. Every metric is normalized only against rows of the same
    /// <see cref="Position"/>; games and wins, not a win rate, so the calculator can shrink.
    /// </summary>
    internal readonly record struct TierInput(
        string Position, int Games, int Wins, double PickRate, double? BanRate);

    /// <summary>
    /// The tier letter, the score that placed it, and the shrunk win rate that score was built from,
    /// which the directory sorts its win-rate column on so the column cannot contradict the tier.
    /// </summary>
    internal readonly record struct TierResult(string Tier, double Score, double ShrunkWinRate);

    /// <summary>
    /// Returns the tier and score of each input, in input order. A single-row set lands in
    /// <see cref="TierS"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="inputs"/> must be one lane's rows: the percentile ranks, the shrinkage prior
    /// and the bucket cutoffs are all computed over the set passed in, and mixing lanes would let a
    /// thin lane top its own peer group. <see cref="ChampionTierListQueryService"/> groups the rows
    /// this already stamped rather than tiering them again, so a row's <c>TierScore</c> is the same
    /// on <c>GET /champions</c> and <c>GET /champions/tierlist</c>.
    /// </remarks>
    public static IReadOnlyList<TierResult> Evaluate(
        IReadOnlyList<TierInput> inputs, ChampionTierOptions options)
    {
        var count = inputs.Count;
        if (count == 0)
        {
            return [];
        }

        // Shrinkage prior: the win rate across the whole set. An all-zero-games field falls back to 0.5
        // so shrinkage stays defined.
        var totalGames = 0L;
        var totalWins = 0L;
        for (var i = 0; i < count; i++)
        {
            totalGames += inputs[i].Games;
            totalWins += inputs[i].Wins;
        }
        var prior = totalGames > 0 ? (double)totalWins / totalGames : 0.5;

        var shrunkWinRates = new double[count];
        for (var i = 0; i < count; i++)
        {
            shrunkWinRates[i] = ShrinkWinRate(inputs[i], prior, options.WinRateShrinkageGames);
        }

        // Ban data is scored only when every row carries one (see the class remarks).
        var hasBanData = true;
        for (var i = 0; i < count; i++)
        {
            if (inputs[i].BanRate is null)
            {
                hasBanData = false;
                break;
            }
        }

        var (pickWeight, banWeight, winWeight) = ResolveWeights(options, hasBanData);

        var pickPercentiles = PercentileRanksByPosition(inputs, i => inputs[i].PickRate);
        var winPercentiles = PercentileRanksByPosition(inputs, i => shrunkWinRates[i]);
        var banPercentiles = hasBanData
            ? PercentileRanksByPosition(inputs, i => inputs[i].BanRate!.Value)
            : null;

        var scores = new double[count];
        for (var i = 0; i < count; i++)
        {
            var score = (pickPercentiles[i] * pickWeight) + (winPercentiles[i] * winWeight);
            if (banPercentiles is not null)
            {
                score += banPercentiles[i] * banWeight;
            }
            scores[i] = score;
        }

        // OrderBy is stable, so equal scores keep the (deterministic) input order; the original index
        // scatters the tiers back into the caller's order.
        var ranked = Enumerable.Range(0, count)
            .OrderByDescending(i => scores[i])
            .ToList();

        var results = new TierResult[count];
        for (var rank = 0; rank < count; rank++)
        {
            var percentile = (double)rank / count;
            var originalIndex = ranked[rank];
            results[originalIndex] = new TierResult(
                TierForPercentile(percentile), scores[originalIndex], shrunkWinRates[originalIndex]);
        }

        return results;
    }

    /// <summary>
    /// <c>(wins + K * prior) / (games + K)</c>; <c>K = 0</c> returns the raw win rate.
    /// </summary>
    private static double ShrinkWinRate(TierInput input, double prior, int shrinkageGames)
    {
        if (shrinkageGames <= 0)
        {
            return input.Games > 0 ? (double)input.Wins / input.Games : prior;
        }

        return (input.Wins + (shrinkageGames * prior)) / (input.Games + shrinkageGames);
    }

    /// <summary>
    /// Drops the ban weight, folded proportionally into pick and win, when the field has no ban data.
    /// </summary>
    private static (double PickWeight, double BanWeight, double WinWeight) ResolveWeights(
        ChampionTierOptions options, bool hasBanData)
    {
        if (hasBanData)
        {
            return (options.PickRateWeight, options.BanRateWeight, options.WinRateWeight);
        }

        var remaining = options.PickRateWeight + options.WinRateWeight;
        if (remaining <= 0)
        {
            // Only BanRateWeight is configured and there is no ban data: an even split keeps the score defined.
            return (0.5, 0, 0.5);
        }

        return (options.PickRateWeight / remaining, 0, options.WinRateWeight / remaining);
    }

    /// <summary>
    /// Each input's rank-percentile in <c>[0, 1]</c> among the inputs of the same position. Ties share
    /// the average rank; a lane of one scores 1.
    /// </summary>
    private static double[] PercentileRanksByPosition(
        IReadOnlyList<TierInput> inputs, Func<int, double> valueOf)
    {
        var count = inputs.Count;
        var result = new double[count];

        foreach (var group in Enumerable.Range(0, count).GroupBy(i => inputs[i].Position, StringComparer.Ordinal))
        {
            var indices = group.ToList();
            if (indices.Count == 1)
            {
                result[indices[0]] = 1.0;
                continue;
            }

            // Each distinct value gets the average of the ranks it occupies, so ties share a percentile.
            var sorted = indices.OrderBy(valueOf).ToList();
            var denominator = sorted.Count - 1;

            var start = 0;
            while (start < sorted.Count)
            {
                var value = valueOf(sorted[start]);
                var end = start;
                while (end + 1 < sorted.Count && valueOf(sorted[end + 1]) == value)
                {
                    end++;
                }

                var averageRank = (start + end) / 2.0;
                var percentile = averageRank / denominator;
                for (var i = start; i <= end; i++)
                {
                    result[sorted[i]] = percentile;
                }

                start = end + 1;
            }
        }

        return result;
    }

    private static string TierForPercentile(double percentile) => percentile switch
    {
        < STierMaxPercentile => TierS,
        < ATierMaxPercentile => TierA,
        < BTierMaxPercentile => TierB,
        < CTierMaxPercentile => TierC,
        _ => TierD,
    };
}
