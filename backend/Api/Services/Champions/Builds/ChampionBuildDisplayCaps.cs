namespace TrueMain.Services.Champions.Builds;

/// <summary>
/// How much of a champion's build surface is served, shared by the two paths that feed the same
/// build panel: the aggregate read (<see cref="ChampionBuildsQueryService"/>, no <c>?vs=</c>) and
/// the live matchup fold (<see cref="LiveBuildVariationAggregator"/>, behind <c>?vs=</c>). The caps
/// describe the component, not the data source: if they differed, picking an opponent would change
/// what a build looks like.
/// </summary>
internal static class ChampionBuildDisplayCaps
{
    /// <summary>
    /// Build tabs served for a slice, most played first; what the tab strip is laid out for.
    /// </summary>
    public const int MaxBuilds = 4;

    /// <summary>
    /// Variations listed per dimension (spells, starters, skill order, boots), most played first. A
    /// matchup slice holds few games, so more rows there would be single games rendered as a trend.
    /// </summary>
    public const int MaxVariations = 3;
}
