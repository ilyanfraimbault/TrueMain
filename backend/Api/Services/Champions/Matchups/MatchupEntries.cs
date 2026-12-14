using TrueMain.ReadModels.Champions;

namespace TrueMain.Services.Champions.Matchups;

/// <summary>
/// One opponent's line before projection: its games and wins, the field it is a share of,
/// and the lane counters behind it when any were measured.
/// </summary>
internal readonly record struct MatchupRow(int Opponent, int Games, int Wins, long TotalGames, LaneOutcome? LaneOutcome);

/// <summary>
/// Lane wins and losses past the threshold (evens are in neither), plus the summed gold and
/// experience gaps at 15 minutes, each over its own sample: rows folded before a gap existed
/// contribute outcomes without it, hence three separate denominators.
/// </summary>
internal readonly record struct LaneOutcome(
    int Wins, int Losses, long GoldDiffSum, int GoldDiffGames, long XpDiffSum, int XpDiffGames)
{
    public int Decided => Wins + Losses;
}

/// <summary>
/// The final projection both matchup reads share (the champion's from the aggregate, one player's
/// live): entries ordered best win rate first. Best / worst slicing is the caller's, on the Wilson
/// bounds rather than this order.
/// </summary>
internal static class MatchupEntries
{
    /// <summary>
    /// Every row is already above its games floor, so games is never zero.
    /// <paramref name="minDecidedLanes"/> is the decided-lane count under which the lane win rate is
    /// withheld.
    /// </summary>
    /// <remarks>
    /// The opponent id breaks ties: win rates collide constantly at these sample sizes, and without a
    /// total order the same request can return the same rows reshuffled, which reads as a data change.
    /// </remarks>
    public static List<ChampionMatchupEntry> ToOrdered(IEnumerable<MatchupRow> rows, int minDecidedLanes)
        => rows
            .Select(x =>
            {
                var (lower, upper) = RateMath.WilsonInterval(x.Wins, x.Games);
                return new ChampionMatchupEntry
                {
                    OpponentChampionId = x.Opponent,
                    Games = x.Games,
                    Wins = x.Wins,
                    WinRate = RateMath.Rate(x.Wins, x.Games),
                    PlayRate = RateMath.Rate(x.Games, x.TotalGames),
                    WinRateLowerBound = lower,
                    WinRateUpperBound = upper,
                    // Decided lanes only, and enough of them; too few is null rather than a rate: "never settled",
                    // "settled once and won" and "always lost" are different facts.
                    DecidedLaneGames = x.LaneOutcome?.Decided ?? 0,
                    LaneWinRate = x.LaneOutcome is { } outcome && outcome.Decided >= Math.Max(1, minDecidedLanes)
                        ? RateMath.Rate(outcome.Wins, outcome.Decided)
                        : null,
                    // Averaged over the lanes the gap was measured on, never decided lanes or games, which are larger
                    // and would drag the average toward zero.
                    GoldDiffLaneGames = x.LaneOutcome?.GoldDiffGames ?? 0,
                    AverageGoldDiffAt15 = x.LaneOutcome is { GoldDiffGames: > 0 } gap
                        ? (double)gap.GoldDiffSum / gap.GoldDiffGames
                        : null,
                    XpDiffLaneGames = x.LaneOutcome?.XpDiffGames ?? 0,
                    AverageXpDiffAt15 = x.LaneOutcome is { XpDiffGames: > 0 } xp
                        ? (double)xp.XpDiffSum / xp.XpDiffGames
                        : null,
                };
            })
            .OrderByDescending(m => m.WinRate)
            .ThenBy(m => m.OpponentChampionId)
            .ToList();
}
