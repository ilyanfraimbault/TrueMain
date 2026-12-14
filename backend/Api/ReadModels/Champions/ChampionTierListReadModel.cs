namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The tier-list view for a single patch, optionally narrowed to one position. Champions are
/// grouped into S to D tiers by a pick-rate, ban-rate and shrunk win-rate blend, tiered per
/// position: an S-tier mid laner is S among mid laners. Thresholds are documented on
/// <see cref="Services.Champions.Directory.ChampionTierCalculator"/>.
/// </summary>
public sealed record ChampionTierListReadModel
{
    /// <summary>Canonical <c>major.minor</c> patch the tiers were computed for.</summary>
    public string PatchVersion { get; init; } = string.Empty;

    /// <summary>
    /// The position the list is scoped to, or <c>null</c> for every position; tiering is
    /// computed within each position either way.
    /// </summary>
    public string? Position { get; init; }

    /// <summary>
    /// Tier groups, S first. Empty tiers are omitted.
    /// </summary>
    public IReadOnlyList<ChampionTierGroupReadModel> Tiers { get; init; } = [];
}

/// <summary>One S/A/B/C/D bucket and the champion rows that fell into it.</summary>
public sealed record ChampionTierGroupReadModel
{
    /// <summary>Tier letter: <c>S</c> / <c>A</c> / <c>B</c> / <c>C</c> / <c>D</c>.</summary>
    public string Tier { get; init; } = string.Empty;

    /// <summary>
    /// Rows in this tier, strongest first by the blended score that placed them.
    /// </summary>
    public IReadOnlyList<ChampionTierEntryReadModel> Entries { get; init; } = [];
}

/// <summary>
/// A single <c>(champion, position)</c> row of the tier list.
/// </summary>
public sealed record ChampionTierEntryReadModel
{
    public int ChampionId { get; init; }

    public string Position { get; init; } = string.Empty;

    public int Games { get; init; }

    public double WinRate { get; init; }

    /// <summary>
    /// The same main-population pick rate as <see cref="ChampionSummaryReadModel.PickRate"/>.
    /// </summary>
    public double PickRate { get; init; }

    /// <summary>
    /// See <see cref="ChampionSummaryReadModel.BanRate"/>. On a patch with no ban data the ban
    /// term drops out of the tier blend and its weight folds into pick and win rate, so tiers
    /// stay comparable across patches.
    /// </summary>
    public double? BanRate { get; init; }
}
