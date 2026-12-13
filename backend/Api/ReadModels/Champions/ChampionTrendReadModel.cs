namespace TrueMain.ReadModels.Champions;

/// <summary>
/// Win-rate and pick-rate evolution for a single champion across recent patches. The series
/// is pinned to one position (the requested one, or the champion's dominant lane on the latest
/// patch) so every point is comparable.
/// </summary>
public sealed record ChampionTrendReadModel
{
    public int ChampionId { get; init; }

    /// <summary>
    /// Position every point is computed for; empty when the champion has no positioned rows.
    /// </summary>
    public string Position { get; init; } = string.Empty;

    /// <summary>
    /// One entry per patch with data for this <c>(champion, position)</c>, oldest first.
    /// </summary>
    public IReadOnlyList<ChampionTrendPoint> Points { get; init; } = [];
}

/// <summary>
/// A single patch's rates, each a fraction in <c>[0, 1]</c>, read from the light per-patch
/// record (<c>champion_patch_stats</c> and the ban pair), which outlives a patch's full
/// aggregates. <see cref="Games"/> is surfaced so the frontend can flag thin patches.
/// </summary>
public sealed record ChampionTrendPoint
{
    public string Patch { get; init; } = string.Empty;

    public double WinRate { get; init; }

    /// <summary>
    /// The main-population pick rate of <see cref="ChampionSummaryReadModel.PickRate"/>, on this patch.
    /// </summary>
    public double PickRate { get; init; }

    /// <summary>
    /// Share of the patch's observed matches that banned this champion, across all elo bands
    /// unless the request carries a rank filter. <see langword="null"/> on patches older than ban
    /// ingestion, so consumers must handle a partly-null series.
    /// </summary>
    public double? BanRate { get; init; }

    public int Games { get; init; }
}
