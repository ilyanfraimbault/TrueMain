using TrueMain.ReadModels.Personas;

namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// One row of the truemains leaderboard (<c>GET /truemains</c>). Identity comes
/// from <c>riot_accounts</c>, ranked from the latest <c>rank_snapshots</c> per
/// account, stats from a participant aggregate on the same page slice, and top
/// champions from <c>main_champion_stats</c> filtered to <c>IsMain=true</c>.
/// </summary>
public sealed record LeaderboardRowReadModel
{
    /// <summary>1-based position on the filtered leaderboard, computed server-side so the UI doesn't need to track <c>(page-1)*pageSize</c>.</summary>
    public int Rank { get; init; }

    public ProfileIdentityReadModel Identity { get; init; } = new();

    /// <summary>One of <c>europe</c>, <c>americas</c>, <c>korea</c>. Rows from platforms outside those buckets never reach the leaderboard.</summary>
    public string Region { get; init; } = string.Empty;

    /// <summary>Null when the account has no rank snapshot yet — those rows sort last via NULLS LAST.</summary>
    public LeaderboardRankedReadModel? Ranked { get; init; }

    public LeaderboardStatsReadModel Stats { get; init; } = new();

    /// <summary>Up to 3 most-played champions, ordered by descending games. Empty when no main-champion analysis has run.</summary>
    public IReadOnlyList<LeaderboardTopChampionReadModel> TopChampions { get; init; }
        = Array.Empty<LeaderboardTopChampionReadModel>();

    /// <summary>
    /// The player's primary and secondary lane, derived from position share across
    /// their main champions (same share logic as the profile, #205). Null when no
    /// main-champion analysis has run, so the UI omits the role icons entirely.
    /// </summary>
    public LeaderboardPositionsReadModel? Positions { get; init; }

    /// <summary>
    /// Dedication score (0..100) for the row's signature champion — the sort key
    /// behind <c>?sort=dedication</c>, and the column shown on every row
    /// whichever sort is active. Under a <c>championId</c> filter the score is
    /// about that champion; otherwise it is about the player's top main. Null
    /// when no main-champion analysis has run for the account.
    /// </summary>
    public DedicationReadModel? Dedication { get; init; }

    /// <summary>
    /// The known player this account belongs to (#2016) — the row shows their name, linking to
    /// <c>/players/{slug}</c>. Null for an account no source attributes to anyone.
    /// </summary>
    public PersonaTagReadModel? Persona { get; init; }
}

/// <summary>
/// Primary / secondary lane for a leaderboard row, derived from the
/// position-share distribution across the player's mains. <see cref="Primary"/>
/// is the highest-share lane; <see cref="Secondary"/> is the next lane whose
/// share clears the noise floor (and is below the primary), null otherwise.
/// Positions are Riot uppercase strings (TOP/JUNGLE/MIDDLE/BOTTOM/UTILITY).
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

    /// <summary>The exact value used for ORDER BY in SQL — exposed so the UI can show the sort key alongside the raw tier/LP.</summary>
    public int Score { get; init; }
}

public sealed record LeaderboardStatsReadModel
{
    /// <summary>Games on the player's tracked main champions, summed from <c>champion_aggregate_scopes</c>. May be 0 while <see cref="Wins"/>/<see cref="Losses"/> are non-zero — those are the overall ranked totals, this counts only tracked mains.</summary>
    public int Games { get; init; }

    /// <summary>Overall ranked-split wins from the latest <c>rank_snapshots</c> row (League-V4), independent of which champions are tracked. Null when the snapshot has no win/loss totals.</summary>
    public int? Wins { get; init; }

    /// <summary>Overall ranked-split losses from the latest <c>rank_snapshots</c> row. Null when the snapshot has no win/loss totals.</summary>
    public int? Losses { get; init; }

    /// <summary><c>wins / (wins + losses)</c> over the overall ranked split (from the latest rank snapshot) when both are known, otherwise null — the frontend hides the cell instead of rendering 0% / NaN.</summary>
    public double? WinRate { get; init; }

    /// <summary>
    /// <c>(kills + assists) / deaths</c> across attributed participant rows, falling back to
    /// <c>(kills + assists) / games</c> on a deathless sample so the value stays on the same
    /// per-game scale as the metrics beside it. Null when there are no attributed rows.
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
    /// True when the player is a one-trick pony on this champion — <see cref="PlayRate"/>
    /// clears the OTP threshold (<c>MainAnalysisOptions.OtpPlayRateThreshold</c>, 85%),
    /// as flagged at ingest time by main analysis. Drives the "OTP" badge on the row.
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
/// Paged response shape for <c>GET /truemains</c>. Mirrors
/// <see cref="MatchSummariesResponse"/> so the frontend's pagination controls
/// behave identically across leaderboard and match-history pages.
/// </summary>
public sealed record LeaderboardResponse
{
    public IReadOnlyList<LeaderboardRowReadModel> Rows { get; init; }
        = Array.Empty<LeaderboardRowReadModel>();

    /// <summary>1-indexed current page.</summary>
    public int Page { get; init; }

    /// <summary>Number of rows per page (the value the service clamped to).</summary>
    public int PageSize { get; init; }

    /// <summary>Total rows across all pages for the active filter — drives the page-count UI.</summary>
    public long Total { get; init; }
}
