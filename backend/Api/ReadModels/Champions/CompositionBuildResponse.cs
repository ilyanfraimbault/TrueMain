namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The win-weighted build recommendation for the requested draft plus its confidence signals:
/// how much data backs it and how close the sample got to the requested composition. Sparse
/// data must read as sparse.
/// </summary>
public sealed record CompositionBuildResponse
{
    public required int ChampionId { get; init; }

    public required string Position { get; init; }

    /// <summary>Normalised patch filter applied, null when unfiltered.</summary>
    public string? Patch { get; init; }

    /// <summary>Resolved elo filter token (<c>ALL</c> when unfiltered).</summary>
    public required string EloBracket { get; init; }

    /// <summary>
    /// True when the draft pinned the role opponent: the matchup is then a hard requirement on
    /// the sampled games, not a ranking signal.
    /// </summary>
    public required bool MatchupRequested { get; init; }

    /// <summary>
    /// False only when the role opponent was requested and no recorded game has that matchup;
    /// the build is then empty and the client falls back to the champion's baseline build.
    /// </summary>
    public required bool MatchupFound { get; init; }

    public required CompositionConfidenceReadModel Confidence { get; init; }

    /// <summary>
    /// How the lane went over exactly the games <see cref="Confidence"/> counts, so the stat line
    /// describes one population.
    /// </summary>
    public required CompositionLaneReadModel Lane { get; init; }

    public required CompositionBuildRecommendation Build { get; init; }
}

/// <summary>
/// Confidence signals of one recommendation. Similarity is 0 when no composition slot was
/// provided: the recommendation then degrades to the champion's most recent games at the position.
/// </summary>
public sealed record CompositionConfidenceReadModel
{
    /// <summary>Games actually aggregated (the selected top-K size).</summary>
    public required int SampleSize { get; init; }

    /// <summary>Candidate games scanned (bounded by the configured pool cap).</summary>
    public required int CandidatePoolSize { get; init; }

    /// <summary>
    /// How many of the aggregated games were piloted by a main of the champion.
    /// </summary>
    public required int TruemainGameCount { get; init; }

    /// <summary>Score a game reproducing every requested slot would reach.</summary>
    public required int MaxPossibleScore { get; init; }

    /// <summary>Mean of score/max over the selected games, in [0, 1].</summary>
    public required double MeanSimilarity { get; init; }
}

/// <summary>
/// The lane at 15 minutes over a recommendation's own sample. Three denominators for three
/// questions: games that could be judged, lanes actually decided, and the judged games again
/// (evens included) for the gaps.
/// </summary>
public sealed record CompositionLaneReadModel
{
    /// <summary>Nothing sampled, or nothing judgeable in it.</summary>
    public static CompositionLaneReadModel Empty { get; } = new();

    /// <summary>
    /// Sampled games where both lane sides had a 15-minute reading: a game that ended before the
    /// mark, or has no timeline, is not a judgeable lane.
    /// </summary>
    public int MeasuredGames { get; init; }

    /// <summary>
    /// Of <see cref="MeasuredGames"/>, those settled past the gold threshold either way. Lanes
    /// inside the band belong to neither side, so this cannot be derived from the measured count.
    /// </summary>
    public int DecidedGames { get; init; }

    /// <summary>
    /// Share of <see cref="DecidedGames"/> the champion was ahead in. <see langword="null"/> when
    /// none were decided, never 0.
    /// </summary>
    public double? WinRate { get; init; }

    /// <summary>
    /// Mean gold gap over the lane opponent at 15 minutes, across <see cref="MeasuredGames"/>,
    /// evens included. <see langword="null"/> when nothing was measured.
    /// </summary>
    public double? AverageGoldDiffAt15 { get; init; }

    /// <summary>
    /// Mean experience gap over the same games.
    /// </summary>
    public double? AverageXpDiffAt15 { get; init; }
}
