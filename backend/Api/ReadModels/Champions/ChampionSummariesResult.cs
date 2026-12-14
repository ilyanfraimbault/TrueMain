namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The ranked directory rows plus the totals computed from the whole resolved patch, before
/// the per-row filters that shape <see cref="Summaries"/>. Cached as one object, so every
/// consumer of the same patch/elo slice shares one total-games computation.
/// </summary>
public sealed record ChampionSummariesResult
{
    /// <summary>
    /// The resolved patch: the requested one when canonical, otherwise the latest in the
    /// aggregate table. Empty when no aggregate data exists yet.
    /// </summary>
    public string PatchVersion { get; init; } = string.Empty;

    /// <summary>
    /// Sum of <c>Games</c> across every matching <c>champion_aggregate_scopes</c> row, including
    /// the below-floor and position-less rows excluded from <see cref="Summaries"/>.
    /// </summary>
    public long TotalGames { get; init; }

    /// <summary>The ranked, tiered <c>(champion, position)</c> rows.</summary>
    public IReadOnlyList<ChampionSummaryReadModel> Summaries { get; init; } = [];
}
