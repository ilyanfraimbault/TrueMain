namespace TrueMain.ReadModels.Champions;

/// <summary>
/// The dominant <see cref="ChampionBuildReadModel"/> tabs for a champion at a given patch and
/// position, each tab keyed by (first completed item, primary keystone).
/// </summary>
public sealed record ChampionResponse
{
    public int ChampionId { get; init; }

    public string Patch { get; init; } = string.Empty;

    public string Position { get; init; } = string.Empty;

    /// <summary>
    /// Elo filter this slice was computed for: <c>ALL</c>, a bare tier (that tier only) or a
    /// <c>TIER_PLUS</c> form (that tier and above), per <c>Core.Lol.Ranking.EloBracket</c>.
    /// </summary>
    public string EloBracket { get; init; } = Core.Lol.Ranking.EloBracket.All;

    /// <summary>
    /// Games in the selected bracket as a fraction of all games on this champion at the resolved
    /// patch and position. Always <c>1.0</c> for <c>ALL</c>.
    /// </summary>
    public double EloCoverage { get; init; } = 1d;

    /// <summary>
    /// False when <see cref="TotalGames"/> is below the minimum-sample floor for a trustworthy
    /// build; the page still renders the data, flagged as low-confidence.
    /// </summary>
    public bool MinSampleMet { get; init; } = true;

    /// <summary>
    /// Total games across the scope, including patterns excluded from <see cref="Builds"/>.
    /// The denominator of <see cref="ChampionBuildReadModel.PickRate"/>.
    /// </summary>
    public int TotalGames { get; init; }

    public int TotalWins { get; init; }

    public IReadOnlyList<ChampionBuildReadModel> Builds { get; init; } = [];
}

/// <summary>
/// One tab on the champion page, keyed by first completed build item and primary keystone,
/// both non-zero.
/// </summary>
public sealed record ChampionBuildReadModel
{
    public int FirstItemId { get; init; }

    public int PrimaryKeystoneId { get; init; }

    public int Games { get; init; }

    public double PickRate { get; init; }

    public double WinRate { get; init; }

    public BuildCoreReadModel Core { get; init; } = new();

    public BuildVariationsReadModel Variations { get; init; } = new();

    /// <summary>
    /// Item tree rooted at <see cref="FirstItemId"/>. The root itself is implicit (the tab
    /// identifies it): this lists its direct children.
    /// </summary>
    public IReadOnlyList<BuildTreeNodeReadModel> BuildTree { get; init; } = [];

    /// <summary>
    /// Top rune pages within this slice. All share the tab's <see cref="PrimaryKeystoneId"/>.
    /// </summary>
    public IReadOnlyList<BuildRunePageReadModel> RunePages { get; init; } = [];
}

/// <summary>
/// Dominant single choice per dimension within a build slice. Each entry duplicates the top
/// alternative in <see cref="BuildVariationsReadModel"/> on purpose, so the header and the full
/// list render independently.
/// </summary>
public sealed record BuildCoreReadModel
{
    public BuildItemPathReadModel? ItemPath { get; init; }

    public BuildItemSetReadModel? Boots { get; init; }

    public BuildItemSetReadModel? StarterItems { get; init; }

    public BuildSummonerSpellsReadModel? SummonerSpells { get; init; }

    public BuildSkillOrderReadModel? SkillOrder { get; init; }

    public BuildRunePageReadModel? RunePage { get; init; }
}

/// <summary>
/// Top-N variations per dimension within the slice, the dominant one included. Rune pages
/// live on <see cref="ChampionBuildReadModel.RunePages"/>.
/// </summary>
public sealed record BuildVariationsReadModel
{
    public IReadOnlyList<BuildItemSetReadModel> Boots { get; init; } = [];

    public IReadOnlyList<BuildItemSetReadModel> StarterItems { get; init; } = [];

    public IReadOnlyList<BuildSummonerSpellsReadModel> SummonerSpells { get; init; } = [];

    public IReadOnlyList<BuildSkillOrderReadModel> SkillOrder { get; init; } = [];
}

public sealed record BuildTreeNodeReadModel
{
    public int ItemId { get; init; }

    public int Games { get; init; }

    public int Wins { get; init; }

    /// <summary>
    /// Pick rate relative to the parent node (<c>games / parent.games</c>; the first item for a
    /// root child). Sums to ≤ 1 across siblings.
    /// </summary>
    public double PickRate { get; init; }

    public IReadOnlyList<BuildTreeNodeReadModel> Children { get; init; } = [];
}

public sealed record BuildItemPathReadModel
{
    public IReadOnlyList<int> ItemIds { get; init; } = [];

    public int Games { get; init; }

    public double PickRate { get; init; }

    public double WinRate { get; init; }
}

public sealed record BuildItemSetReadModel
{
    public IReadOnlyList<int> ItemIds { get; init; } = [];

    public int Games { get; init; }

    public double PickRate { get; init; }

    public double WinRate { get; init; }
}

public sealed record BuildSummonerSpellsReadModel
{
    public int Spell1Id { get; init; }

    public int Spell2Id { get; init; }

    public int Games { get; init; }

    public double PickRate { get; init; }

    public double WinRate { get; init; }
}

public sealed record BuildSkillOrderReadModel
{
    public IReadOnlyList<string> Sequence { get; init; } = [];

    public int Games { get; init; }

    public double PickRate { get; init; }

    public double WinRate { get; init; }
}

public sealed record BuildRunePageReadModel
{
    public int PrimaryStyleId { get; init; }

    public int PrimaryKeystoneId { get; init; }

    public int PrimaryPerk1Id { get; init; }

    public int PrimaryPerk2Id { get; init; }

    public int PrimaryPerk3Id { get; init; }

    public int SecondaryStyleId { get; init; }

    public int SecondaryPerk1Id { get; init; }

    public int SecondaryPerk2Id { get; init; }

    public int StatOffense { get; init; }

    public int StatFlex { get; init; }

    public int StatDefense { get; init; }

    public int Games { get; init; }

    public double PickRate { get; init; }

    public double WinRate { get; init; }
}
