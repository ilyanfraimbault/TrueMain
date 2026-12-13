namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The top-K most similar games plus the confidence signals the recommendation layer surfaces.
/// </summary>
public sealed class CompositionMatchesResult
{
    public required int ChampionId { get; init; }

    public required string Position { get; init; }

    /// <summary>Normalised patch filter applied, null when unfiltered.</summary>
    public string? Patch { get; init; }

    /// <summary>Candidate games actually scanned (bounded by the configured pool cap).</summary>
    public required int CandidatePoolSize { get; init; }

    /// <summary>
    /// How many of the selected games were piloted by a main of the champion.
    /// </summary>
    public required int TruemainGameCount { get; init; }

    /// <summary>
    /// Score a game reproducing every requested slot would reach; zero when
    /// the request carried no composition slots.
    /// </summary>
    public required int MaxPossibleScore { get; init; }

    /// <summary>
    /// Mean of <c>Score / MaxPossibleScore</c> over the selected games, 0 when
    /// no slot was requested or nothing was selected.
    /// </summary>
    public required double MeanSimilarity { get; init; }

    /// <summary>
    /// True when the request pinned the role opponent. The matchup is then a hard requirement:
    /// only games with that exact matchup are selectable.
    /// </summary>
    public required bool MatchupRequested { get; init; }

    /// <summary>
    /// False only when the role opponent was requested and no scanned game contains that matchup;
    /// <see cref="Matches"/> is then empty.
    /// </summary>
    public required bool MatchupFound { get; init; }

    /// <summary>
    /// Selected games. With a pinned role opponent, every game of the matchup in the retained
    /// window, newest first, bounded by the pool cap; without one, the most similar games at the
    /// position: mains first, then best score, recency breaking ties.
    /// </summary>
    public required IReadOnlyList<CompositionMatchRef> Matches { get; init; }
}

/// <summary>
/// One selected game: the keys needed to load the participant's build, its similarity weight,
/// outcome and pilot. The provenance drawer lists the selection back, so the pilot and the main
/// flag survive the selection rather than being re-derived.
/// </summary>
public sealed class CompositionMatchRef
{
    public required string MatchId { get; init; }

    public required int ParticipantId { get; init; }

    public required int Score { get; init; }

    public required bool Win { get; init; }

    public required DateTime GameStartTimeUtc { get; init; }

    /// <summary>Puuid of the player who piloted the champion in that game; empty for a truncated seat, which keeps none.</summary>
    public required string Puuid { get; init; }

    /// <summary>
    /// True when the game only lives on as truncated seats past match retention: its build facts
    /// are read from them, and it has no timeline and no row to list.
    /// </summary>
    public bool IsTruncated { get; init; }

    /// <summary>
    /// True when <see cref="Puuid"/> is an active main of the champion: a vote multiplier in the
    /// aggregation and the first selection tier when the pool is capped.
    /// </summary>
    public required bool IsTruemain { get; init; }

    /// <summary>
    /// True when the game was played on the recommendation's patch: carries the patch vote
    /// multiplier without re-deriving a patch from a game version.
    /// </summary>
    public required bool IsCurrentPatch { get; init; }
}
