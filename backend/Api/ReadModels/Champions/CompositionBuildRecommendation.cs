namespace TrueMain.ReadModels.Champions;

/// <summary>
/// Build recommendation aggregated from the top-K most similar games, win-weighted, in the
/// champion page's build vocabulary. Every dimension is nullable: a sparse top-K drops the
/// dimension instead of fabricating one.
/// </summary>
public sealed record CompositionBuildRecommendation
{
    /// <summary>Games the aggregation ran over (the top-K size).</summary>
    public int GamesConsidered { get; init; }

    public int Wins { get; init; }

    public BuildRunePageReadModel? RunePage { get; init; }

    public BuildItemSetReadModel? StarterItems { get; init; }

    /// <summary>Single-element item set, mirroring the champion-page shape.</summary>
    public BuildItemSetReadModel? Boots { get; init; }

    /// <summary>
    /// Most supported opening of the completed-items build order (up to the first three
    /// legendaries, in completion order).
    /// </summary>
    public BuildItemPathReadModel? CorePath { get; init; }

    public BuildSummonerSpellsReadModel? SummonerSpells { get; init; }

    public BuildSkillOrderReadModel? SkillOrder { get; init; }

    /// <summary>
    /// First completed item of <see cref="CorePath"/> (the build-tree root),
    /// 0 when no core path was resolved.
    /// </summary>
    public int FirstItemId { get; init; }

    /// <summary>
    /// Pruned item-progression tree of the sampled games that opened with <see cref="FirstItemId"/>.
    /// </summary>
    public IReadOnlyList<BuildTreeNodeReadModel> BuildTree { get; init; } = [];
}
