namespace TrueMain.ReadModels.Champions;

/// <summary>
/// How a champion performed at a position against every lane opponent (same
/// <c>TeamPosition</c>, opposite <c>TeamId</c>) over the scoped games.
///
/// Global slices read the pre-aggregated <c>champion_matchup_stats</c>; the player-scoped
/// route is computed live from <c>match_participants</c>, because the aggregate has no
/// account dimension.
///
/// The leaderboard drops opponents below the larger of
/// <see cref="TrueMain.Options.ChampionsListOptions.MinMatchupGames"/> and
/// <see cref="TrueMain.Options.ChampionsListOptions.MinMatchupPlayRate"/> × the
/// champion's total matchup games in the same scope; the search applies neither.
/// The best / worst slicing ranks by the Wilson bounds, not by <see cref="ChampionMatchupEntry.WinRate"/>.
/// </summary>
public sealed record ChampionMatchupsResponse
{
    public int ChampionId { get; init; }

    public string Position { get; init; } = string.Empty;

    /// <summary>
    /// Resolved patch the slice was computed for (<c>major.minor</c>), or
    /// <see langword="null"/> when the caller did not pin a patch and the
    /// slice spans every patch with data.
    /// </summary>
    public string? Patch { get; init; }

    /// <summary>
    /// One entry per lane opponent above the minimum-games floor, ordered by
    /// <see cref="ChampionMatchupEntry.WinRate"/> descending.
    /// </summary>
    public IReadOnlyList<ChampionMatchupEntry> Matchups { get; init; } = [];
}

/// <summary>
/// A single lane opponent's head-to-head line: how the champion fared against
/// this opponent across the scoped games.
/// </summary>
public sealed record ChampionMatchupEntry
{
    public int OpponentChampionId { get; init; }

    public int Games { get; init; }

    public int Wins { get; init; }

    /// <summary>
    /// <see cref="Wins"/> / <see cref="Games"/>. <see cref="Games"/> is always
    /// at least the minimum-games floor here, so this never divides by zero.
    /// </summary>
    public double WinRate { get; init; }

    /// <summary>
    /// Share this opponent holds of the champion's total matchup games in the same
    /// scope, before any floor: the quantity
    /// <see cref="TrueMain.Options.ChampionsListOptions.MinMatchupPlayRate"/> is expressed in.
    /// Zero on the player-scoped route, whose live join is narrowed to the one opponent.
    /// </summary>
    public double PlayRate { get; init; }

    /// <summary>
    /// Lower bound of the 95% Wilson interval around <see cref="WinRate"/>, and the key the
    /// best-matchups list is ranked by: ranking the raw rate would surface the thinnest samples.
    /// </summary>
    public double WinRateLowerBound { get; init; }

    /// <summary>
    /// Upper bound of the same interval, and the key the worst-matchups list is ranked by,
    /// ascending: a bad matchup is one whose ceiling is low.
    /// </summary>
    public double WinRateUpperBound { get; init; }

    /// <summary>
    /// Share of decided lanes the champion won against this opponent: ahead by more than
    /// the configured gold threshold at 15 minutes. The denominator is
    /// <see cref="DecidedLaneGames"/>, since a game without a timeline, one that ended before
    /// 15 minutes, or a lane inside the threshold band cannot be judged.
    /// <see langword="null"/> below <see cref="TrueMain.Options.ChampionsListOptions.MinDecidedLaneGames"/>
    /// on global slices; a player-scoped slice has no floor. Never a substitute zero.
    /// </summary>
    public double? LaneWinRate { get; init; }

    /// <summary>
    /// Lanes actually decided, the sample <see cref="LaneWinRate"/> rests on.
    /// </summary>
    public int DecidedLaneGames { get; init; }

    /// <summary>
    /// Mean gold gap over the lane opponent at 15 minutes, signed from the champion's
    /// point of view, averaged over <see cref="GoldDiffLaneGames"/>.
    /// <see langword="null"/> when unmeasured, never 0: 0 would read as a dead-even lane.
    /// </summary>
    public double? AverageGoldDiffAt15 { get; init; }

    /// <summary>
    /// Lanes <see cref="AverageGoldDiffAt15"/> is averaged over, so the client can withhold
    /// a verdict on a small sample.
    /// </summary>
    public int GoldDiffLaneGames { get; init; }

    /// <summary>
    /// Mean experience gap over the lane opponent at 15 minutes, signed from the champion's
    /// point of view. <see langword="null"/> when unmeasured, never 0.
    /// </summary>
    public double? AverageXpDiffAt15 { get; init; }

    /// <summary>
    /// Lanes <see cref="AverageXpDiffAt15"/> is averaged over. Its own counter, since some
    /// rows carry a gold gap and no XP gap.
    /// </summary>
    public int XpDiffLaneGames { get; init; }
}
