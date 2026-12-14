namespace TrueMain.Services;

/// <summary>
/// Shared ratio arithmetic for in-memory projections. Not for EF-translated expressions, which
/// keep the inline form so the division stays in SQL.
/// </summary>
internal static class RateMath
{
    /// <summary>
    /// <paramref name="part"/> as a share of <paramref name="total"/>, an empty denominator giving
    /// <c>0</c>.
    /// </summary>
    /// <remarks>
    /// Only where 0 is the answer: a share of a sample that exists. Where an empty denominator means
    /// "nothing was measured", 0 is a fabricated number and <see cref="RateOrNull"/> is the one to
    /// call, keeping "no games" apart from "games, no wins" (a dash rather than 0% on the front).
    /// </remarks>
    public static double Rate(long part, long total)
        => total == 0 ? 0d : (double)part / total;

    /// <summary>
    /// <paramref name="part"/> as a share of <paramref name="total"/>, or <see langword="null"/> when
    /// the denominator is empty.
    /// </summary>
    public static double? RateOrNull(long part, long total)
        => total == 0 ? null : (double)part / total;

    /// <summary>
    /// Win rate from nullable win / loss counters (rank snapshots can lack
    /// them); <see langword="null"/> when either counter is unknown or no
    /// games were played.
    /// </summary>
    public static double? WinRate(int? wins, int? losses)
    {
        if (wins is null || losses is null)
        {
            return null;
        }

        var total = wins.Value + losses.Value;
        return total == 0 ? null : (double)wins.Value / total;
    }

    /// <summary>
    /// z for a 95% two-sided interval. Not configurable: it is what the bounds mean, and moving it
    /// would silently redefine every caller's "at worst".
    /// </summary>
    private const double WilsonZ = 1.959963984540054d;

    /// <summary>
    /// Wilson score interval for a win rate at 95% confidence. <c>(0, 1)</c> for an empty sample.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Wilson rather than the normal interval because the samples here are where the normal
    /// approximation breaks: small n and rates far from 50%. A 9-1 record's normal interval runs past
    /// 1.0; Wilson stays inside [0, 1] and asymmetric, which makes the bounds usable as a ranking key.
    /// </para>
    /// <para>
    /// Sorting on the raw rate puts the thinnest lines on top, since variance produces the biggest
    /// numbers. The lower bound asks how good a line is at worst, which a thin sample cannot answer
    /// confidently and so cannot win on.
    /// </para>
    /// </remarks>
    public static (double Lower, double Upper) WilsonInterval(int wins, int games)
    {
        if (games <= 0)
        {
            return (0d, 1d);
        }

        var n = (double)games;
        var p = wins / n;
        var z2 = WilsonZ * WilsonZ;
        var denominator = 1d + z2 / n;
        var centre = (p + z2 / (2d * n)) / denominator;
        var margin = WilsonZ * Math.Sqrt(p * (1d - p) / n + z2 / (4d * n * n)) / denominator;

        return (Math.Max(0d, centre - margin), Math.Min(1d, centre + margin));
    }

    /// <summary>
    /// KDA over an aggregated sample. With no recorded death the ratio is undefined, so it falls back
    /// to <c>(kills + assists) / games</c>, the KDA with exactly one death per game.
    /// </summary>
    /// <remarks>
    /// The fallback divides by <paramref name="games"/>, not 1: every metric beside KDA is a per-game
    /// average, and dividing by 1 would print a career total on a per-game row. Shared by the mains
    /// comparison and the leaderboard, so the two cannot disagree for one player.
    /// </remarks>
    public static double Kda(long kills, long deaths, long assists, long games)
    {
        var takedowns = kills + assists;

        if (deaths > 0)
        {
            return (double)takedowns / deaths;
        }

        return games <= 0 ? 0d : (double)takedowns / games;
    }
}
