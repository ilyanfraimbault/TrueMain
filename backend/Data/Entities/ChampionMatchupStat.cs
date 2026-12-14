namespace Data.Entities;

/// <summary>
/// Pre-aggregated champion-vs-lane-opponent record for the global matchups leaderboard. One row per
/// (champion, position, opponent, patch) slice on the configured queue, counting the games of mains
/// of the champion side (<c>Data.Aggregation.ChampionCohort</c>) against whoever held that lane.
/// Additive facts only, with no sample floor, so the read side can fold rows to the requested patch
/// scope and apply its floors on the merged total. The player-scoped slice stays live.
/// </summary>
public class ChampionMatchupStat
{
    public Guid Id { get; set; }

    public int ChampionId { get; set; }

    /// <summary>Lane of the champion side (TOP/JUNGLE/MIDDLE/BOTTOM/UTILITY).</summary>
    public string TeamPosition { get; set; } = string.Empty;

    public int OpponentChampionId { get; set; }

    /// <summary>Canonical major.minor patch (e.g. "16.4").</summary>
    public string Patch { get; set; } = string.Empty;

    /// <summary>
    /// Per-tier elo band of the champion side (see <c>Core.Lol.Ranking.EloBracket</c>):
    /// the aggregate is split by the tracked player's rank at game time, so a
    /// rank-filtered read seeks the bands it wants and the unfiltered read sums
    /// every band. <c>UNRANKED</c> for games with no usable rank snapshot.
    /// </summary>
    public string EloBracket { get; set; } = string.Empty;

    public int Games { get; set; }

    public int Wins { get; set; }

    /// <summary>
    /// Matches where both lane participants have a 15-minute snapshot, i.e. where a lane outcome could
    /// be judged. Separate from <see cref="Games"/>: a match with no timeline, or one that ended before
    /// 15 minutes, is a game but not a judgeable lane, and dividing by <see cref="Games"/> would
    /// understate every lane win rate.
    /// </summary>
    public int LaneGames { get; set; }

    /// <summary>
    /// Of <see cref="LaneGames"/>, those where the champion was ahead of its lane
    /// opponent by more than the configured gold threshold at 15 minutes.
    /// </summary>
    public int LaneWins { get; set; }

    /// <summary>
    /// Of <see cref="LaneGames"/>, those where the champion was *behind* by more than
    /// the same threshold. Stored rather than derived because a threshold creates a
    /// third outcome: lanes inside the band are neither won nor lost, and
    /// <c>LaneGames - LaneWins</c> would count those as losses. The even count is
    /// <c>LaneGames - LaneWins - LaneLosses</c>, and the lane win rate divides by
    /// <c>LaneWins + LaneLosses</c> — the decided lanes only.
    /// </summary>
    public int LaneLosses { get; set; }

    /// <summary>
    /// Sum of the champion's gold gap over its lane opponent at 15 minutes, over the lanes counted in
    /// <see cref="LaneGoldDiffGames"/>. Signed, and summed rather than bucketed so the read side owns the
    /// band edges and moving them needs no re-fold, unlike <c>LaneOutcomeRules.GoldLeadThreshold</c>,
    /// which defines the stored win/loss counters.
    /// </summary>
    public long LaneGoldDiffSum { get; set; }

    /// <summary>
    /// Lanes <see cref="LaneGoldDiffSum"/> covers: the average gap is
    /// <c>LaneGoldDiffSum / LaneGoldDiffGames</c>, unknown when this is 0.
    ///
    /// <para>
    /// A second denominator rather than <see cref="LaneGames"/>: rows folded before the sum existed have
    /// lane games and no sum, and dividing by <see cref="LaneGames"/> would report them as a +0 gold gap
    /// out of data never collected. Frozen patches are never recomputed, so those rows stay incomplete.
    /// </para>
    /// </summary>
    public int LaneGoldDiffGames { get; set; }

    /// <summary>
    /// Sum of the champion's experience gap over its lane opponent at 15 minutes, over the lanes counted
    /// in <see cref="LaneXpDiffGames"/>. Summed for the same reason as <see cref="LaneGoldDiffSum"/>.
    ///
    /// <para>
    /// Beside the gold gap because the two disagree: gold answers "who bought more", XP "who is bigger".
    /// A lane won on kills and lost on waves shows a gold lead over an XP deficit, and a lane won on pure
    /// farm the opposite. Neither implies the other.
    /// </para>
    /// </summary>
    public long LaneXpDiffSum { get; set; }

    /// <summary>
    /// Lanes <see cref="LaneXpDiffSum"/> covers: the average gap is <c>LaneXpDiffSum / LaneXpDiffGames</c>,
    /// unknown when this is 0. Its own denominator so a row with gold and no XP never reads as a +0 XP gap.
    /// </summary>
    public int LaneXpDiffGames { get; set; }

    public DateTime AggregatedAtUtc { get; set; }
}
