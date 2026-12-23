using TrueMain.ReadModels.Personas;

namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// One row of the truemains leaderboard. Identity comes from <c>riot_accounts</c>, rank from the
/// latest <c>rank_snapshots</c>, stats from a participant aggregate on the page slice, and top
/// champions from <c>main_champion_stats</c> mains.
/// </summary>
public sealed record LeaderboardRowReadModel
{
    /// <summary>1-based position on the filtered leaderboard.</summary>
    public int Rank { get; init; }

    public ProfileIdentityReadModel Identity { get; init; } = new();

    /// <summary>One of <c>europe</c>, <c>americas</c>, <c>korea</c>. Rows from platforms outside those buckets never reach the leaderboard.</summary>
    public string Region { get; init; } = string.Empty;

    /// <summary>Null when the account has no rank snapshot yet; those rows sort last.</summary>
    public LeaderboardRankedReadModel? Ranked { get; init; }

    public LeaderboardStatsReadModel Stats { get; init; } = new();

    /// <summary>Up to 3 most-played champions, ordered by descending games. Empty when no main-champion analysis has run.</summary>
    public IReadOnlyList<LeaderboardTopChampionReadModel> TopChampions { get; init; }
        = Array.Empty<LeaderboardTopChampionReadModel>();

    /// <summary>
    /// The player's primary and secondary lane, from position share across their main champions.
    /// Null when no main-champion analysis has run.
    /// </summary>
    public LeaderboardPositionsReadModel? Positions { get; init; }

    /// <summary>
    /// Truemain score for the row's signature champion: the <c>?sort=dedication</c> key, shown
    /// whichever sort is active. About the filtered champion under a <c>championId</c> filter,
    /// otherwise the player's top main. Null when no main-champion analysis has run.
    /// </summary>
    public DedicationReadModel? Dedication { get; init; }

    /// <summary>
    /// The known player this account belongs to, linking to <c>/players/{slug}</c>. Null for an
    /// account no source attributes to anyone.
    /// </summary>
    public PersonaTagReadModel? Persona { get; init; }
}

/// <summary>
/// Primary and secondary lane, from the position-share distribution across the player's mains.
/// <see cref="Secondary"/> is the next lane whose share clears the noise floor, null otherwise.
/// </summary>
public sealed record LeaderboardPositionsReadModel
{
    public string Primary { get; init; } = string.Empty;

    /// <summary>Second lane when its share is meaningful (≥ the share floor and below the primary), otherwise null.</summary>
    public string? Secondary { get; init; }
}

public sealed record LeaderboardRankedReadModel
{
    public string Tier { get; init; } = string.Empty;
    public string Division { get; init; } = string.Empty;
    public int LeaguePoints { get; init; }

    /// <summary>The exact ORDER BY value, so the UI can show the sort key beside the raw tier/LP.</summary>
    public int Score { get; init; }
}

public sealed record LeaderboardStatsReadModel
{
    /// <summary>Games on the player's tracked main champions, from <c>champion_aggregate_scopes</c>. Can be 0 while <see cref="Wins"/>/<see cref="Losses"/> are not: those are the overall ranked totals.</summary>
    public int Games { get; init; }

    /// <summary>Overall ranked-split wins from the latest <c>rank_snapshots</c> row (League-V4), independent of which champions are tracked. Null when the snapshot has no win/loss totals.</summary>
    public int? Wins { get; init; }

    /// <summary>Overall ranked-split losses from the latest <c>rank_snapshots</c> row. Null when the snapshot has no win/loss totals.</summary>
    public int? Losses { get; init; }

    /// <summary><c>wins / (wins + losses)</c> over the ranked split, from the latest rank snapshot; null unless both are known.</summary>
    public double? WinRate { get; init; }

    /// <summary>
    /// <c>(kills + assists) / deaths</c> across attributed participant rows, falling back to
    /// <c>(kills + assists) / games</c> on a deathless sample so it stays on a per-game scale.
    /// Null when there are no attributed rows.
    /// </summary>
    public double? Kda { get; init; }
}

public sealed record LeaderboardTopChampionReadModel
{
    public int ChampionId { get; init; }

    public int Games { get; init; }

    /// <summary>The player's authoritative play rate for this champion (0..1), as stored by main analysis (<c>games / total games on the account</c>).</summary>
    public double PlayRate { get; init; }

    /// <summary>
    /// True when <see cref="PlayRate"/> clears <c>MainAnalysisOptions.OtpPlayRateThreshold</c>, as
    /// flagged by main analysis. Drives the OTP badge.
    /// </summary>
    public bool IsOtp { get; init; }

    /// <summary>Keystone rune of the player's dominant build for this champion. Null when no aggregated build exists for the player on this champion.</summary>
    public int? PrimaryKeystoneId { get; init; }

    /// <summary>Secondary rune tree of the player's dominant build for this champion. Null when no aggregated build exists.</summary>
    public int? SecondaryStyleId { get; init; }

    /// <summary>First completed item of the player's dominant build for this champion. Null when no aggregated build exists.</summary>
    public int? FirstItemId { get; init; }
}

/// <summary>
/// Paged response for <c>GET /truemains</c>, shaped like <see cref="MatchSummariesResponse"/> so
/// pagination behaves the same on both pages.
/// </summary>
public sealed record LeaderboardResponse
{
    public IReadOnlyList<LeaderboardRowReadModel> Rows { get; init; }
        = Array.Empty<LeaderboardRowReadModel>();

    public int Page { get; init; }

    /// <summary>Rows per page, as clamped by the service.</summary>
    public int PageSize { get; init; }

    /// <summary>Total rows across all pages for the active filter.</summary>
    public long Total { get; init; }
}
