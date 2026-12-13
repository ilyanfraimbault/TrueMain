using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// Quality thresholds for the <c>GET /truemains</c> leaderboard, bound from
/// <c>TruemainsLeaderboard:*</c>.
/// </summary>
public sealed class TruemainsLeaderboardOptions : IApiOptions
{
    public const string SectionName = "TruemainsLeaderboard";

    static string IApiOptions.Section => SectionName;

    /// <summary>
    /// Minimum positioned ranked-solo games in its main-analysis window an account needs to appear on
    /// the leaderboard, compared against <c>main_champion_stats.TotalMatches</c>. TotalMatches saturates
    /// at <c>MainAnalysis.MatchesToConsider</c>, so a value above that cap fails the boot
    /// (<c>AddTrueMainTruemains</c>) instead of silently emptying the leaderboard. A value at or below
    /// <c>MainAnalysis.MinMatchesToEvaluate</c> is a no-op, since mains are only set above it. Set to 0
    /// to disable.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MinRankedGames { get; set; } = 20;
}
