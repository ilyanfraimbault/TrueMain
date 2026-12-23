namespace TrueMain.ReadModels.Truemains;

/// <summary>
/// One match row in the truemain match history feed: the data needed to render the collapsed
/// accordion header.
/// </summary>
public sealed record MatchSummaryReadModel
{
    public string MatchId { get; init; } = string.Empty;

    public int QueueId { get; init; }

    public string GameMode { get; init; } = string.Empty;

    public DateTime GameStartTimeUtc { get; init; }

    public int GameDurationSeconds { get; init; }

    /// <summary>
    /// True for a game past match retention, read from its truncated seats: it has no detail to open,
    /// and its CS, kill participation, LP and grade were not kept.
    /// </summary>
    public bool IsTruncated { get; init; }

    public MatchSummarySelfReadModel Self { get; init; } = new();

    /// <summary>
    /// Every participant in row order (teamId 100 then 200), self included, so the frontend renders
    /// the versus thumbnails without re-sorting.
    /// </summary>
    public IReadOnlyList<MatchSummaryParticipantReadModel> Participants { get; init; }
        = Array.Empty<MatchSummaryParticipantReadModel>();
}

/// <summary>
/// The viewing player's slice of the match.
/// </summary>
public sealed record MatchSummarySelfReadModel
{
    public int ChampionId { get; init; }

    public int ChampionLevel { get; init; }

    public int Summoner1Id { get; init; }

    public int Summoner2Id { get; init; }

    /// <summary>Riot primary perk style (the keystone's tree).</summary>
    public int PrimaryStyleId { get; init; }

    /// <summary>Riot secondary perk style.</summary>
    public int SubStyleId { get; init; }

    /// <summary>
    /// The keystone perk id (slot 0 of the primary tree). Zero when the perk page failed to ingest;
    /// the frontend falls back to the tree icon.
    /// </summary>
    public int KeystoneId { get; init; }

    public int Kills { get; init; }

    public int Deaths { get; init; }

    public int Assists { get; init; }

    /// <summary>Sum of lane minions + neutral monsters.</summary>
    public int Cs { get; init; }

    /// <summary>Kill participation 0..1 — <c>(kills + assists) / teamKills</c>, 0 when the team scored no kills.</summary>
    public double KillParticipation { get; init; }

    /// <summary>Inventory slots 0..5 (length 6) — the trinket is in <see cref="TrinketItemId"/>.</summary>
    public IReadOnlyList<int> Items { get; init; } = Array.Empty<int>();

    public int TrinketItemId { get; init; }

    /// <summary>
    /// Riot's role-bound slot, outside the six inventory slots: a bot laner's boots once the
    /// role quest is done, the other roles' quest reward. 0 when empty or not recorded.
    /// </summary>
    public int RoleBoundItemId { get; init; }

    /// <summary>100 = blue side, 200 = red side.</summary>
    public int TeamId { get; init; }

    /// <summary>
    /// The viewing player's Riot team position, from the PUUID-matched self participant. Null when
    /// Riot assigned none. Exposed so the frontend need not re-identify self by (team, champion),
    /// which is ambiguous in queues allowing duplicate champions.
    /// </summary>
    public string? Position { get; init; }

    public bool Win { get; init; }

    /// <summary>
    /// LP gained or lost on this match. Not derived yet: always null.
    /// </summary>
    public int? LpDelta { get; init; }

    /// <summary>
    /// TrueMain performance score for this game, 0–100, computed with the same scorer and inputs as
    /// the match detail payload so the row and the expanded panel agree.
    /// </summary>
    public int PerformanceScore { get; init; }

    /// <summary>
    /// 1-based rank of this player's <see cref="PerformanceScore"/> among the
    /// match's participants (1 = best of all 10).
    /// </summary>
    public int Placement { get; init; }

    /// <summary>True when this participant is the top-scoring player on the winning side.</summary>
    public bool IsMvp { get; init; }

    /// <summary>True when this participant is the top-scoring player on the losing side.</summary>
    public bool IsAce { get; init; }
}

public sealed record MatchSummaryParticipantReadModel
{
    public int ChampionId { get; init; }

    public int TeamId { get; init; }

    /// <summary>
    /// Riot team position. Null when Riot did not assign one; the frontend then falls back to raw
    /// participant order.
    /// </summary>
    public string? Position { get; init; }

    /// <summary>Riot game name (Riot ID prefix). Null when the participant is not a tracked account.</summary>
    public string? GameName { get; init; }

    /// <summary>Riot tag line (Riot ID suffix). Null when the participant is not a tracked account.</summary>
    public string? TagLine { get; init; }
}

/// <summary>
/// Paged response. <see cref="Total"/> counts the player's matches across all pages, for a
/// page-number pagination control.
/// </summary>
public sealed record MatchSummariesResponse
{
    public IReadOnlyList<MatchSummaryReadModel> Matches { get; init; }
        = Array.Empty<MatchSummaryReadModel>();

    public int Page { get; init; }

    /// <summary>Matches per page, as clamped by the service.</summary>
    public int PageSize { get; init; }

    /// <summary>Total matches for the player across all pages.</summary>
    public long Total { get; init; }
}
