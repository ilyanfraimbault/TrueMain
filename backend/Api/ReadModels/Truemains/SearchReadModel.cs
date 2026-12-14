using TrueMain.ReadModels.Personas;

namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// A short, ranked list of accounts whose <c>GameName</c> matches the query. The population
/// mirrors the leaderboard's, so search is a faster way into the same list.
/// </summary>
public sealed record SearchResponse
{
    public IReadOnlyList<SearchResultReadModel> Results { get; init; }
        = Array.Empty<SearchResultReadModel>();

    /// <summary>
    /// Known players whose name matches the term, best first, at most five. Empty when the query
    /// carries a tag: a <c>Name#TAG</c> asks for one account, not a person.
    /// </summary>
    public IReadOnlyList<SearchPlayerReadModel> Players { get; init; }
        = Array.Empty<SearchPlayerReadModel>();
}

/// <summary>A known player in the search results, linking to <c>/players/{slug}</c>.</summary>
public sealed record SearchPlayerReadModel
{
    public PersonaTagReadModel Persona { get; init; } = new();

    /// <summary>The person's tracked accounts. Never 0: a person with none is not returned.</summary>
    public int AccountCount { get; init; }

    /// <summary>The picture of the person's first channel that has one; null when none does.</summary>
    public string? PictureUrl { get; init; }

    /// <summary>The best-ranked tracked account's icon.</summary>
    public int? ProfileIconId { get; init; }

    /// <summary>The best-ranked tracked account's rank; null when it is unranked.</summary>
    public SearchRankedReadModel? Ranked { get; init; }
}

public sealed record SearchResultReadModel
{
    public ProfileIdentityReadModel Identity { get; init; } = new();

    /// <summary>One of <c>europe</c>, <c>americas</c>, <c>korea</c>. Mirrors the leaderboard's region slug.</summary>
    public string Region { get; init; } = string.Empty;

    /// <summary>
    /// Latest ranked cell for the account. Null when it has no rank snapshot yet, which the ranked
    /// gate on the population makes transient.
    /// </summary>
    public SearchRankedReadModel? Ranked { get; init; }

    /// <summary>
    /// Up to 3 most-played champion ids, the leaderboard row's slice. Empty when no main-champion
    /// analysis has run yet.
    /// </summary>
    public IReadOnlyList<int> TopChampionIds { get; init; } = Array.Empty<int>();

    /// <summary>
    /// Primary and secondary lane, derived like the leaderboard's (<c>MainPositions</c>). Null when
    /// no main-champion analysis has run.
    /// </summary>
    public LeaderboardPositionsReadModel? Positions { get; init; }
}

public sealed record SearchRankedReadModel
{
    public string Tier { get; init; } = string.Empty;

    public string Division { get; init; } = string.Empty;

    public int LeaguePoints { get; init; }
}
