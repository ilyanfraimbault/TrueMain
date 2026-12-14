namespace Data.Entities;

public class RiotAccount
{
    public Guid Id { get; set; }

    // required (not init): Puuid and PlatformId are mandatory at construction, but
    // both are reassigned by the pipeline — Puuid on 404 re-resolution
    // (AccountRefreshProcess) and PlatformId on a region-transfer upsert
    // (AccountUpsertService) — so they keep a settable accessor.
    public required string Puuid { get; set; }

    // Not required: account-v1 owns GameName/TagLine, so a summoner-v4 insert
    // (AccountUpsertService) deliberately leaves the empty-string default until the
    // next AccountRefresh cycle resolves the Riot ID.
    public string GameName { get; set; } = string.Empty;

    public string? TagLine { get; set; }

    public required string PlatformId { get; set; }

    public string? SummonerId { get; set; }

    public int ProfileIconId { get; set; }

    public int SummonerLevel { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public DateTime? LastProfileSyncAtUtc { get; set; }

    public DateTime? LastRankSyncAtUtc { get; set; }

    public DateTime? LastMainCalcAtUtc { get; set; }

    public DateTime? LastMatchIngestAtUtc { get; set; }

    /// <summary>
    /// Ranked games this account has played according to the most recent ladder reading: the wins plus
    /// losses on its latest rank snapshot. Null when no reading carried them (unranked, or a tier the ladder
    /// sweep does not cover).
    /// </summary>
    /// <remarks>
    /// Denormalised onto the account because it is part of an ORDER BY over the claimable set: a lateral join
    /// to the newest snapshot per account is a query the claim cannot afford per candidate row.
    /// </remarks>
    public int? LadderGames { get; set; }

    /// <summary>
    /// The value <see cref="LadderGames"/> held when this account's matches were last ingested, or at the
    /// ladder reading that found it empty or above the count. The difference is how many ranked games the
    /// player has played since: the signal the claim orders by.
    /// </summary>
    public int? LadderGamesAtLastIngest { get; set; }

    /// <summary>
    /// Last time <c>MainActivityProcess</c> asked champion mastery whether this account still plays its
    /// mains. Throttles that call to one per <c>MainActivity:RecheckAfterHours</c> and orders the selection
    /// (never-checked first, then oldest).
    /// </summary>
    public DateTime? LastActivityCheckAtUtc { get; set; }

    /// <summary>
    /// Start time of the most recent ingested match this account played, stamped by match ingestion on
    /// accounts holding a main and on accounts already ingested once. An account seen in a match within
    /// <c>MainActivity:InactiveAfterDays</c> is still playing, so the mastery check skips it until its
    /// mastery facts are that old. An ingested account with no main seen in a game newer than its
    /// <see cref="LastMainCalcAtUtc"/> is due for main analysis again: no claim class revisits it.
    /// </summary>
    public DateTime? LastSeenInMatchAtUtc { get; set; }

    /// <summary>
    /// When <see cref="ProfileIconId"/> and <see cref="SummonerLevel"/> were last observed: the summoner-v4
    /// read time, or the start of the ingested match that carried them. Match ingestion only overwrites them
    /// from a newer game, so replaying an old match never brings back a stale icon. Null until seen.
    /// </summary>
    public DateTime? SummonerObservedAtUtc { get; set; }

    public MatchIngestStatus MatchIngestStatus { get; set; } = MatchIngestStatus.Idle;

    public DateTime? MatchIngestClaimedAtUtc { get; set; }

    /// <summary>
    /// Lifecycle state against the Riot API. <see cref="RiotAccountStatus.Invalid"/>
    /// rows no longer resolve by PUUID and are skipped by every refresh/ingest
    /// selection so the pipeline stops retrying a permanent 404.
    /// </summary>
    public RiotAccountStatus Status { get; set; } = RiotAccountStatus.Active;

    /// <summary>
    /// Denormalised leaderboard sort key derived from the account's latest
    /// rank (tier/division/LP), maintained by the rank ingestion writer. Null
    /// when the account has no known/ranked tier (sorts last). This is an
    /// ordering key, not a displayed rank.
    /// </summary>
    public int? Score { get; set; }
}
