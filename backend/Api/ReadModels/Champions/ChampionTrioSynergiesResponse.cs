namespace TrueMain.ReadModels.Champions;

/// <summary>
/// Trio completions for an already-chosen duo: what should the third pick be?
/// Computed on demand from <c>match_participants</c>, narrowed first to the games the pair
/// played together, rather than pre-aggregated: the triple space is far larger than the pair
/// space and almost entirely empty.
/// The pair figures are therefore counted over the retained matches, while the duo endpoint
/// also reads frozen older patches; <see cref="PairGames"/> is returned so the two windows are
/// not confused.
/// </summary>
public sealed record ChampionTrioSynergiesResponse
{
    public int ChampionId { get; init; }

    public string Position { get; init; } = string.Empty;

    public int PartnerChampionId { get; init; }

    public string PartnerPosition { get; init; } = string.Empty;

    /// <summary>
    /// Resolved patch (<c>major.minor</c>), or <see langword="null"/> for every
    /// patch still inside the retention window.
    /// </summary>
    public string? Patch { get; init; }

    /// <summary>
    /// Minimum games a trio needed to appear in <see cref="Completions"/>, so a caller can tell
    /// "not played often enough" from "no good third".
    /// </summary>
    public int MinGames { get; init; }

    /// <summary>
    /// Games the duo played together in the live window: the ceiling of every completion's sample.
    /// </summary>
    public int PairGames { get; init; }

    public int PairWins { get; init; }

    /// <summary>
    /// <see cref="PairWins"/> / <see cref="PairGames"/>, or 0 when the duo has no
    /// recorded games in the window.
    /// </summary>
    public double PairWinRate { get; init; }

    /// <summary>
    /// One entry per third pick above the floor, by <see cref="ChampionTrioSynergyEntry.Synergy"/>
    /// descending. Empty whenever the duo is too rare, which is expected, not an error.
    /// </summary>
    public IReadOnlyList<ChampionTrioSynergyEntry> Completions { get; init; } = [];
}

/// <summary>A single third pick's line for the chosen duo.</summary>
public sealed record ChampionTrioSynergyEntry
{
    public int ChampionId { get; init; }

    public string Position { get; init; } = string.Empty;

    /// <summary>Games the full trio played together.</summary>
    public int Games { get; init; }

    public int Wins { get; init; }

    public double WinRate { get; init; }

    /// <summary>
    /// Games behind the third pick's marginal win rate, read from the duo slice's baseline table
    /// so both judge a champion against the same reference.
    /// </summary>
    public int BaselineGames { get; init; }

    public double BaselineWinRate { get; init; }

    /// <summary>
    /// What the trio should have won given all three marginals: the queried
    /// champion's own rate plus both allies', combined in log-odds space against
    /// the cohort reference point.
    /// </summary>
    public double ExpectedWinRate { get; init; }

    /// <summary><see cref="WinRate"/> − <see cref="ExpectedWinRate"/>.</summary>
    public double Synergy { get; init; }
}
