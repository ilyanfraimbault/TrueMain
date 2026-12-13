namespace TrueMain.ReadModels.Ops;

/// <summary>
/// One Riot ID's intake state, for bulk callers deciding whether an account is worth seeding:
/// do we have it, is it still usable, and when did we last ingest it.
/// <see cref="AccountExplorerReadModel"/> is the full trace, too heavy to ask in bulk.
/// </summary>
public sealed record AccountFreshnessReadModel
{
    /// <summary>The Riot ID as the caller spelled it, so a response can be matched back.</summary>
    public string GameName { get; init; } = string.Empty;

    public string TagLine { get; init; } = string.Empty;

    public string PlatformId { get; init; } = string.Empty;

    /// <summary>False when no account carries this Riot ID on this platform.</summary>
    public bool Known { get; init; }

    /// <summary>
    /// <c>Active</c> or <c>Invalid</c> (account-v1 already 404'd on the stored puuid). Null when
    /// <see cref="Known"/> is false.
    /// </summary>
    public string? Status { get; init; }

    /// <summary>
    /// When match ingestion last ran for this account. Null both when unknown and when tracked but
    /// never claimed; <see cref="Known"/> separates them, and the second is the one worth acting on.
    /// </summary>
    public DateTime? LastMatchIngestAtUtc { get; init; }
}

/// <summary>Response for <c>POST /ops/accounts/freshness</c>.</summary>
public sealed record AccountFreshnessResponse
{
    public IReadOnlyList<AccountFreshnessReadModel> Accounts { get; init; } = [];
}
