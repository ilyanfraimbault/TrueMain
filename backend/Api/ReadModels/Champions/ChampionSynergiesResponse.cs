namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The teammates a tracked player on this champion won more (or less) with than their
/// individual win rates predicted, read from <c>champion_synergy_stats</c>.
/// Ranked by <see cref="ChampionSynergyEntry.Synergy"/>, not
/// <see cref="ChampionSynergyEntry.WinRate"/>: a raw pair win rate mostly restates how
/// strong the two champions are on their own.
/// </summary>
public sealed record ChampionSynergiesResponse
{
    public int ChampionId { get; init; }

    /// <summary>Lane the champion is played in for this slice.</summary>
    public string Position { get; init; } = string.Empty;

    /// <summary>
    /// Resolved patch (<c>major.minor</c>), or <see langword="null"/> when the
    /// slice spans every patch with data.
    /// </summary>
    public string? Patch { get; init; }

    /// <summary>
    /// The partner lane the caller narrowed to, or <see langword="null"/> when
    /// every lane is included.
    /// </summary>
    public string? PartnerPosition { get; init; }

    /// <summary>
    /// Minimum games a pair needed to appear in <see cref="Partners"/>, so the caller can explain
    /// an empty list.
    /// </summary>
    public int MinGames { get; init; }

    /// <summary>
    /// Games behind <see cref="ChampionWinRate"/>. Zero means <see cref="Partners"/> is
    /// necessarily empty.
    /// </summary>
    public int ChampionGames { get; init; }

    /// <summary>
    /// The champion's own win rate at this lane over the scoped games. One of the
    /// two inputs to every entry's expected win rate.
    /// </summary>
    public double ChampionWinRate { get; init; }

    /// <summary>
    /// Win rate of the whole tracked cohort in the scope: the reference point ally win rates are
    /// measured against, published so the expected values are reproducible.
    /// </summary>
    public double CohortWinRate { get; init; }

    /// <summary>
    /// One entry per qualifying teammate, ordered by
    /// <see cref="ChampionSynergyEntry.Synergy"/> descending (best partner first).
    /// </summary>
    public IReadOnlyList<ChampionSynergyEntry> Partners { get; init; } = [];
}

/// <summary>A single teammate's synergy line.</summary>
public sealed record ChampionSynergyEntry
{
    public int PartnerChampionId { get; init; }

    /// <summary>Lane the partner played, always different from the champion's.</summary>
    public string PartnerPosition { get; init; } = string.Empty;

    /// <summary>Games the two were on the same team, at these two lanes.</summary>
    public int Games { get; init; }

    public int Wins { get; init; }

    /// <summary>
    /// <see cref="Wins"/> / <see cref="Games"/>; <see cref="Games"/> is at least the
    /// <c>minGames</c> floor.
    /// </summary>
    public double WinRate { get; init; }

    /// <summary>
    /// Share of the champion's own games this partner was on the team for: the quantity
    /// <see cref="TrueMain.Options.ChampionsListOptions.MinSynergyPlayRate"/> floors.
    /// </summary>
    public double PlayRate { get; init; }

    /// <summary>
    /// Games behind <see cref="PartnerBaselineWinRate"/>: every game this champion was a tracked
    /// player's teammate, so at least <see cref="Games"/>.
    /// </summary>
    public int PartnerBaselineGames { get; init; }

    /// <summary>
    /// The partner's marginal win rate: how often a tracked player's team won with this champion
    /// at this lane on it. Not the partner's solo win rate as a tracked main: that population
    /// specializes in the champion, and mixing the two biases every expectation upward.
    /// </summary>
    public double PartnerBaselineWinRate { get; init; }

    /// <summary>
    /// What the pair should have won given the two marginals and the cohort
    /// reference point, combined in log-odds space (<c>Core.Lol.Synergy.SynergyMath</c>).
    /// </summary>
    public double ExpectedWinRate { get; init; }

    /// <summary>
    /// <see cref="WinRate"/> − <see cref="ExpectedWinRate"/>. Positive means the
    /// pairing added something beyond the two champions being individually good.
    /// </summary>
    public double Synergy { get; init; }
}
