namespace Data.Entities;

/// <summary>
/// Master row of the aggregate schema: one row per
/// (riot_account_id, champion_id, game_version, platform_id, queue_id, position, elo_bracket)
/// slice, carrying the scope-level totals (Games / Wins / aggregated-at).
/// Per-combo counts live on <see cref="ChampionAggregatePattern"/> with
/// FKs to the deduplicated <c>ChampionDim*</c> tables — the scope itself
/// owns no dimension rows, only the slice identity and its totals.
/// </summary>
public class ChampionAggregateScope
{
    public Guid Id { get; set; }

    public Guid RiotAccountId { get; set; }
    public RiotAccount RiotAccount { get; set; } = null!;
    public int ChampionId { get; set; }
    public string GameVersion { get; set; } = string.Empty;
    public string PlatformId { get; set; } = string.Empty;
    public int QueueId { get; set; }
    public string Position { get; set; } = string.Empty;

    /// <summary>
    /// Elo bucket of the contributing games, derived from the player's ranked
    /// tier at game time — the nearest <c>rank_snapshots</c> capture to each
    /// game's start (see <c>Core.Lol.Ranking.EloBracket</c>). One scope row per
    /// persisted bracket; the synthetic <c>ALL</c> bracket is the read-time
    /// union of these rows and is never stored.
    /// </summary>
    public string EloBracket { get; set; } = string.Empty;

    /// <summary>
    /// Whether the contributing account was a main of this champion (<c>main_champion_stats.IsMain</c>) when
    /// the slice was aggregated: the site's "truemain" population.
    ///
    /// <para>
    /// A property of the whole row, never of individual games: a scope is keyed on one account, one champion
    /// and one platform, the key of <c>main_champion_stats</c>. So the truemains filter is a single boolean
    /// (<c>WHERE "IsMain"</c>) and the unfiltered read is the superset.
    /// </para>
    ///
    /// <para>
    /// Frozen with the rest of the slice: an old patch's scopes are never re-aggregated, so their flag stays
    /// what the account was when the aggregate was built, consistent with every other number on the row.
    /// </para>
    ///
    /// <para>
    /// Defaults to <see langword="true"/>, matching the column default. EF always writes a non-nullable
    /// bool, so the database default never applies to a new row; an object initialiser that omits it should
    /// not seed a non-main. The aggregation always assigns it explicitly.
    /// </para>
    /// </summary>
    public bool IsMain { get; set; } = true;

    public int Games { get; set; }
    public int Wins { get; set; }

    /// <summary>
    /// Kill / death / assist totals summed across the scope's games, so the truemains leaderboard derives a
    /// player's KDA from the frozen aggregates instead of <c>match_participants</c>, which retention deletes.
    /// Scopes aggregated before these columns existed carry 0 and are never re-aggregated.
    /// </summary>
    public int Kills { get; set; }
    public int Deaths { get; set; }
    public int Assists { get; set; }

    public DateTime LastGameStartTimeUtc { get; set; }
    public DateTime AggregatedAtUtc { get; set; }
}
