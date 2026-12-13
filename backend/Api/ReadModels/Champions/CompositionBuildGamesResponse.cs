using TrueMain.ReadModels.Truemains;

namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The games a composition recommendation was computed from, in selection order, one page at
/// a time. Separate from the recommendation because the matchup page refetches the build on
/// every draft edit, and most visits never open this panel.
/// </summary>
public sealed record CompositionBuildGamesResponse
{
    public required int ChampionId { get; init; }

    public required string Position { get; init; }

    /// <summary>Normalised patch filter applied, null when unfiltered.</summary>
    public string? Patch { get; init; }

    /// <summary>1-indexed page returned (after clamping).</summary>
    public required int Page { get; init; }

    /// <summary>Page size the server actually used (after clamping).</summary>
    public required int PageSize { get; init; }

    /// <summary>Selected games across all pages — the recommendation's sample.</summary>
    public required long Total { get; init; }

    /// <summary>
    /// Selected games past match retention: they count in the recommendation but keep nothing to
    /// list, so they are outside <see cref="Total"/> and the pages.
    /// </summary>
    public int TruncatedGames { get; init; }

    /// <summary>
    /// Score a game reproducing every requested slot would reach; the denominator of each game's
    /// <see cref="CompositionGameReadModel.Score"/>. Zero when the draft carried no composition
    /// slot: the ratio is then undefined rather than 0%.
    /// </summary>
    public required int MaxPossibleScore { get; init; }

    /// <summary>
    /// The page's games, in the selection's own order: games piloted by a main
    /// of the champion first, then best similarity, recency breaking ties.
    /// </summary>
    public required IReadOnlyList<CompositionGameReadModel> Games { get; init; }
}

/// <summary>
/// One sampled game: the collapsed match row, its similarity score, and its pilot.
/// </summary>
public sealed record CompositionGameReadModel
{
    /// <summary>Similarity score of the game, out of <c>MaxPossibleScore</c>.</summary>
    public required int Score { get; init; }

    /// <summary>True when the pilot is an active main of the champion.</summary>
    public required bool IsTruemain { get; init; }

    /// <summary>
    /// The pilot's Riot identity, null when the participant has no resolved Riot account.
    /// </summary>
    public CompositionGamePilotReadModel? Pilot { get; init; }

    /// <summary>The pilot's slice of the game, in the match-feed row shape.</summary>
    public required MatchSummaryReadModel Match { get; init; }
}

/// <summary>Riot identity of a sampled game's pilot.</summary>
public sealed record CompositionGamePilotReadModel
{
    public required string GameName { get; init; }

    public string? TagLine { get; init; }

    /// <summary>Riot profile icon id, 0 when never resolved.</summary>
    public required int ProfileIconId { get; init; }
}
