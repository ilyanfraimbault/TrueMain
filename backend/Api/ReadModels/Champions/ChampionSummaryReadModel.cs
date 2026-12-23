namespace TrueMain.ReadModels.Champions;

/// <summary>
/// One <c>(champion, position)</c> row of the champion directory, computed against a single
/// patch. A champion played in several lanes surfaces once per lane.
/// </summary>
public sealed record ChampionSummaryReadModel
{
    public int ChampionId { get; init; }

    public int Games { get; init; }

    public int Wins { get; init; }

    public double WinRate { get; init; }

    /// <summary>
    /// The win rate pulled toward its lane's overall win rate in proportion to how few games it
    /// rests on, <c>(wins + K * prior) / (games + K)</c>: the value the tier calculator scores.
    /// The win-rate column sorts and colours on it so a thin sample neither tops the column nor
    /// takes the decisive colour; the raw win rate stays the figure shown.
    /// </summary>
    public double ShrunkWinRate { get; init; }

    /// <summary>
    /// Share of TrueMain games on this position taken by this champion: a main-population pick
    /// rate, whose denominator is the scoped games for this position on the patch, not every
    /// observed game.
    /// </summary>
    public double PickRate { get; init; }

    /// <summary>
    /// Share of this champion's own games played on this position: its role distribution.
    /// </summary>
    public double LanePlayRate { get; init; }

    public int TrueMainCount { get; init; }

    /// <summary>
    /// Share of the observed matches on this patch that banned the champion. Lane-independent,
    /// so every row of a champion carries the same value.
    /// <see langword="null"/> means "not observed", not "never banned": patches older than ban
    /// ingestion cannot be backfilled, and clients render the gap rather than 0%.
    /// Its denominator is every observed match, unlike <see cref="PickRate"/>, so the two are
    /// not addable into a presence figure.
    /// </summary>
    public double? BanRate { get; init; }

    /// <summary>
    /// Performance tier (<c>S</c> to <c>D</c>), computed by
    /// <see cref="Services.Champions.Directory.ChampionTierCalculator"/> from a pick-rate,
    /// ban-rate and shrunk win-rate blend, then bucketed by percentile within this row's own
    /// position, so a thin lane cannot out-rank a much larger one for having few peers.
    /// </summary>
    public string Tier { get; init; } = string.Empty;

    /// <summary>
    /// The blended score that placed this row in <see cref="Tier"/>, within its own position.
    /// Matches the score <c>GET /champions/tierlist</c> computes for the same row and scope.
    /// </summary>
    public double TierScore { get; init; }

    public string Position { get; init; } = string.Empty;

    public string PatchVersion { get; init; } = string.Empty;

    public DateTime LastUpdatedAtUtc { get; init; }

    /// <summary>
    /// Most-played build for this row on the active patch. Null when no pattern rows exist.
    /// </summary>
    public TopBuildReadModel? TopBuild { get; init; }
}
