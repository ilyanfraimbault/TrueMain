using Data.Entities;
namespace TrueMain.ReadModels.Ops;

/// <summary>
/// Everything the pipeline knows about one Riot ID, for the admin account explorer: identity,
/// tracking/lease state, the candidate funnel, the main-champion rows and the rank history.
/// <para>
/// It answers "why does this player not show up on the site?", so no state is inferred from
/// an absent row without saying so. An unknown Riot ID is a 200 with <see cref="State"/> =
/// <c>NeverDiscovered</c>, never a 404. Retention-bounded counts carry their window.
/// </para>
/// <para>
/// Database-only: the API holds no Riot client, so this cannot tell "never discovered" from
/// "does not exist at Riot".
/// </para>
/// </summary>
public sealed record AccountExplorerReadModel
{
    /// <summary>The Riot ID and region the answer was resolved for, echoed back.</summary>
    public AccountExplorerQueryReadModel Query { get; init; } = new();

    /// <summary>
    /// One-word verdict, resolved first-match-wins (see <see cref="AccountPipelineState"/>). The
    /// booleans behind it stay exposed below: the state is a headline, not the source of truth.
    /// </summary>
    public AccountPipelineState State { get; init; }

    /// <summary>
    /// The state in a sentence, built server-side so every consumer explains it identically.
    /// </summary>
    public string StateDetail { get; init; } = string.Empty;

    /// <summary>Null when no <c>riot_accounts</c> row matches the Riot ID.</summary>
    public AccountExplorerIdentityReadModel? Identity { get; init; }

    /// <summary>
    /// The other accounts carrying the same Riot ID. <c>(GameName, TagLine, PlatformId)</c> is not
    /// unique (Riot IDs are recyclable), so the resolver picks the most recently active row and
    /// lists the rest here.
    /// </summary>
    public IReadOnlyList<AccountExplorerAccountRefReadModel> OtherAccountsWithSameRiotId { get; init; } = [];

    /// <summary>Null when there is no account row to track.</summary>
    public AccountExplorerTrackingReadModel? Tracking { get; init; }

    /// <summary>Null when there is no account row to count games for.</summary>
    public AccountExplorerMatchesIngestedReadModel? MatchesIngested { get; init; }

    /// <summary>
    /// The account's <c>main_candidates</c> rows, highest score first. Always empty when
    /// <see cref="Identity"/> is null: candidates are keyed on <c>(PlatformId, Puuid)</c> and carry
    /// no Riot ID, so one whose account is not upserted yet is unreachable from a Riot ID search.
    /// </summary>
    public IReadOnlyList<AccountExplorerCandidateReadModel> Candidates { get; init; } = [];

    /// <summary>
    /// The manual "add a main" request behind this account, if any: the only reliable manual-seed
    /// signal. Matched on PUUID and platform when the account exists, otherwise on the Riot ID
    /// text, so a seed that never resolved is still visible.
    /// </summary>
    public SeedRequestReadModel? SeedRequest { get; init; }

    /// <summary>The <c>main_champion_stats</c> rows plus the thresholds that judged them.</summary>
    public AccountExplorerMainsReadModel Mains { get; init; } = new();

    /// <summary>
    /// Rank snapshots, most recent first, capped at <c>AccountExplorerPanelReads.RankSnapshotCap</c>.
    /// At most one row per UTC day, solo queue only, never pruned by retention: gaps here are gaps
    /// in play, not in storage.
    /// </summary>
    public IReadOnlyList<AccountExplorerRankSnapshotReadModel> RankSnapshots { get; init; } = [];
}

/// <summary>
/// The verdict ladder, resolved in declaration order: the first matching state wins.
/// </summary>
public enum AccountPipelineState
{
    /// <summary>
    /// No <c>riot_accounts</c> row and no seed request for this Riot ID. Says nothing about
    /// whether the Riot ID exists: this read never calls Riot.
    /// </summary>
    NeverDiscovered,

    /// <summary>
    /// No account row, but a manual seed request exists, not drained yet or failed to resolve.
    /// </summary>
    SeedRequestedOnly,

    /// <summary>
    /// <c>RiotAccount.Status = Invalid</c>: account-v1 404s on the PUUID and <c>AccountRefresh</c>
    /// could not recover it by Riot ID. Excluded from every refresh and ingest selection.
    /// </summary>
    Invalidated,

    /// <summary>
    /// In the match-ingestion population: a <c>Queued</c> candidate, an active main, or both.
    /// </summary>
    Tracked,

    /// <summary>
    /// Was a main and no longer is: <c>IsMain</c> rows exist and none is still <c>IsActive</c>.
    /// </summary>
    Retired,

    /// <summary>
    /// <c>MainAnalysis</c> has written rows for this account but promoted none past the adaptive
    /// <c>IsMain</c> floor.
    /// </summary>
    NotAMain,

    /// <summary>
    /// Candidate rows exist but <c>main_champion_stats</c> is empty: never analysed.
    /// </summary>
    CandidateOnly,

    /// <summary>
    /// The account exists and nothing else: no candidate, no main row, not in the ingest population.
    /// </summary>
    Discovered
}

/// <summary>The request as the service resolved it.</summary>
public sealed record AccountExplorerQueryReadModel
{
    public string GameName { get; init; } = string.Empty;

    public string TagLine { get; init; } = string.Empty;

    /// <summary>The requested platform id (e.g. "EUW1"), or null when the search was region-wide.</summary>
    public string? Region { get; init; }
}

/// <summary>
/// The resolved account's identity and the per-process freshness stamps that say
/// when each half of the pipeline last touched it.
/// </summary>
public sealed record AccountExplorerIdentityReadModel
{
    public Guid RiotAccountId { get; init; }

    public string Puuid { get; init; } = string.Empty;

    public string GameName { get; init; } = string.Empty;

    public string? TagLine { get; init; }

    public string PlatformId { get; init; } = string.Empty;

    public int ProfileIconId { get; init; }

    public int SummonerLevel { get; init; }

    /// <summary>The <c>RiotAccountStatus</c> name: "Active" or "Invalid".</summary>
    public RiotAccountStatus Status { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime UpdatedAtUtc { get; init; }

    /// <summary>Last successful account-v1 identity resolution by <c>AccountRefresh</c>.</summary>
    public DateTime? LastProfileSyncAtUtc { get; init; }

    /// <summary>
    /// Last successful league-v4 read. Stamped even when the rank was unchanged, so it is a
    /// freshness stamp, not a change log.
    /// </summary>
    public DateTime? LastRankSyncAtUtc { get; init; }

    /// <summary>
    /// Last time <c>MainAnalysis</c> ran on this account. Can be newer than every
    /// row's <c>CalculatedAtUtc</c> — see
    /// <see cref="AccountExplorerMainRowReadModel.AnalysisSkipped"/>.
    /// </summary>
    public DateTime? LastMainCalcAtUtc { get; init; }

    /// <summary>
    /// Last successful champion-mastery check by <c>MainActivity</c>. A failed lookup leaves it
    /// untouched, which makes it a "the retirement was confirmed" marker.
    /// </summary>
    public DateTime? LastActivityCheckAtUtc { get; init; }

    /// <summary>Last completed match-ingestion pass over this account.</summary>
    public DateTime? LastMatchIngestAtUtc { get; init; }

    /// <summary>
    /// Denormalised rank sort key from the latest snapshot. Null, not zero, when never seen ranked.
    /// </summary>
    public int? RankScore { get; init; }
}

/// <summary>One of the other accounts sharing this Riot ID.</summary>
public sealed record AccountExplorerAccountRefReadModel
{
    public Guid RiotAccountId { get; init; }

    public string Puuid { get; init; } = string.Empty;

    public string PlatformId { get; init; } = string.Empty;

    public RiotAccountStatus Status { get; init; }

    public DateTime? LastMatchIngestAtUtc { get; init; }
}

/// <summary>
/// Whether the account is in the match-ingestion population, and where its lease stands.
/// Every threshold that would turn these into a verdict is Ingestor configuration the API
/// cannot see, so this reports timestamps and ages and never calls a lease stale.
/// </summary>
public sealed record AccountExplorerTrackingReadModel
{
    /// <summary>
    /// True when the account satisfies either membership arm of the ingest claim, derived the way
    /// <c>ClaimAccountsForMatchIngestAtomicallyAsync</c> derives it.
    /// </summary>
    public bool IsTracked { get; init; }

    /// <summary>
    /// Which arm selects the account; null when neither does.
    /// </summary>
    public AccountTrackingArm? TrackedVia { get; init; }

    /// <summary>True when an <c>IsMain</c> + <c>IsActive</c> row exists.</summary>
    public bool HasActiveMain { get; init; }

    /// <summary>
    /// True when a candidate sits at <c>Queued</c>. It is the claim's new-candidate arm only while
    /// the account was never ingested; <see cref="TrackedVia"/> applies that rule.
    /// </summary>
    public bool HasQueuedCandidate { get; init; }

    /// <summary>The <c>MatchIngestStatus</c> name: "Idle" or "Processing".</summary>
    public MatchIngestStatus MatchIngestStatus { get; init; }

    /// <summary>When the current lease was taken; null while Idle.</summary>
    public DateTime? MatchIngestClaimedAtUtc { get; init; }

    /// <summary>
    /// Age of the current claim. Compare against the Ingestor's
    /// <c>MatchIngestion:ClaimLeaseMinutes</c> to judge whether a run died holding the lease.
    /// </summary>
    public double? ClaimAgeSeconds { get; init; }

    public DateTime? LastMatchIngestAtUtc { get; init; }

    /// <summary>
    /// True when <see cref="LastMatchIngestAtUtc"/> is null. Never-ingested accounts sort first in
    /// the claim query, so this plus a tracked flag means the queue has not drained that far yet.
    /// </summary>
    public bool NeverIngested { get; init; }
}

/// <summary>
/// How many games the pipeline holds for this account. The three counts are not
/// interchangeable (retention bounds one, the aggregates cover only main champions), so each
/// is reported with the population it counts.
/// </summary>
public sealed record AccountExplorerMatchesIngestedReadModel
{
    /// <summary>
    /// Live <c>match_participants</c> rows for the PUUID: every champion and queue, but bounded by
    /// retention.
    /// </summary>
    public long LiveParticipantCount { get; init; }

    /// <summary>
    /// Start of the surviving window, measured off the rows rather than the retention config.
    /// Null when nothing survives.
    /// </summary>
    public DateTime? OldestRetainedGameStartUtc { get; init; }

    /// <summary>End of the surviving window. Null when nothing survives.</summary>
    public DateTime? NewestRetainedGameStartUtc { get; init; }

    /// <summary>
    /// Career games summed from the frozen <c>champion_aggregate_scopes</c>, which retention never
    /// deletes, but which only fold main champions.
    /// </summary>
    public long CareerGamesFromAggregates { get; init; }

    /// <summary>Distinct patches covered by those frozen scopes.</summary>
    public int AggregatedPatchCount { get; init; }

    /// <summary>
    /// Oldest <c>LastGameStartTimeUtc</c> across the scopes: a lower bound on how far the frozen
    /// history reaches, since a scope records only its most recent game.
    /// </summary>
    public DateTime? OldestAggregatedGameStartUtc { get; init; }

    /// <summary>
    /// Sample size of the most recent <c>MainAnalysis</c> pass, capped by
    /// <c>MainAnalysis:MatchesToConsider</c>. A ceiling, not a total.
    /// </summary>
    public int? LastAnalysisSampleSize { get; init; }

    /// <summary>
    /// True when the frozen aggregates prove games existed that the live rows no longer hold.
    /// False does not mean nothing was pruned: off-main games leave no trace to detect.
    /// </summary>
    public bool Pruned { get; init; }

    /// <summary>The sentence explaining <see cref="Pruned"/> either way.</summary>
    public string PrunedNote { get; init; } = string.Empty;
}

/// <summary>One <c>rank_snapshots</c> row.</summary>
public sealed record AccountExplorerRankSnapshotReadModel
{
    public DateTime CapturedAtUtc { get; init; }

    public string Tier { get; init; } = string.Empty;

    public string Division { get; init; } = string.Empty;

    public int LeaguePoints { get; init; }

    /// <summary>Queue totals from league-v4; null on snapshots taken before they were recorded.</summary>
    public int? Wins { get; init; }

    public int? Losses { get; init; }
}
