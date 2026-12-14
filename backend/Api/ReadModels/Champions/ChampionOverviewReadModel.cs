namespace TrueMain.ReadModels.Champions;

/// <summary>
/// Homepage-sized snapshot of the champion directory: the all-time games-analyzed total plus
/// a short, pre-sorted slice of the strongest rows, so the homepage never fetches and sorts
/// the full directory. The slice is scoped to the active patch, with no elo bracket filter.
/// </summary>
public sealed record ChampionOverviewReadModel
{
    /// <summary>
    /// Canonical <c>major.minor</c> patch <see cref="TopRows"/> was computed for: the patch the
    /// site serves, which skips a patch too thin to fill a directory.
    /// Says nothing about <see cref="GamesAnalyzed"/>.
    /// </summary>
    public string PatchVersion { get; init; } = string.Empty;

    /// <summary>
    /// Every game the aggregate table holds for the tracked queue, all patches summed. Not
    /// patch-scoped on purpose: a figure printed without a qualifier must not drop every time a
    /// patch rolls over. Counts below-floor and position-less scopes too.
    /// </summary>
    public long GamesAnalyzed { get; init; }

    /// <summary>
    /// The strongest rows on the patch, tier-then-score ordered (S first,
    /// strongest within a tier first), truncated to the requested limit.
    /// </summary>
    public IReadOnlyList<ChampionOverviewRowReadModel> TopRows { get; init; } = [];
}

/// <summary>One row of <see cref="ChampionOverviewReadModel.TopRows"/>: the homepage teaser's shape, not the full directory row.</summary>
public sealed record ChampionOverviewRowReadModel
{
    public int ChampionId { get; init; }

    public string Position { get; init; } = string.Empty;

    /// <summary>See <see cref="ChampionSummaryReadModel.Tier"/>.</summary>
    public string Tier { get; init; } = string.Empty;

    public int Games { get; init; }

    public double WinRate { get; init; }

    public double PickRate { get; init; }

    /// <summary>See <see cref="ChampionSummaryReadModel.BanRate"/>.</summary>
    public double? BanRate { get; init; }
}
