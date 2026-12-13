using Data.Entities;
namespace TrueMain.ReadModels.Ops;

/// <summary>
/// A page of main-candidate rows for the admin Candidates panel, most relevant first.
/// <see cref="Total"/> counts the rows matching the active filters up to a cap: past it,
/// <see cref="Total"/> is the cap and <see cref="TotalCapped"/> is true.
/// </summary>
public sealed record CandidatesReadModel
{
    public IReadOnlyList<CandidateRowReadModel> Candidates { get; init; } = [];

    public long Total { get; init; }

    /// <summary>
    /// True when more rows match than the count reads: <see cref="Total"/> is then a lower bound.
    /// </summary>
    public bool TotalCapped { get; init; }

    public int Page { get; init; }

    public int PageSize { get; init; }
}

/// <summary>
/// A single <c>MainCandidate</c> in the list. The Riot ID fields come from the joined
/// <c>RiotAccount</c>, null while the account is not resolved yet (a candidate is discovered
/// from mastery before its account is upserted).
/// </summary>
public sealed record CandidateRowReadModel
{
    public Guid Id { get; init; }

    public string PlatformId { get; init; } = string.Empty;

    public string Puuid { get; init; } = string.Empty;

    /// <summary>Joined from <c>RiotAccount</c> on PUUID; null when not yet resolved.</summary>
    public string? GameName { get; init; }

    /// <summary>Joined from <c>RiotAccount</c> on PUUID; null when not yet resolved.</summary>
    public string? TagLine { get; init; }

    public int ChampionId { get; init; }

    public long ChampionPoints { get; init; }

    public int ChampionRankInMasteryTop { get; init; }

    public double Score { get; init; }

    public MainCandidateStatus Status { get; init; }

    public DateTime DiscoveredAtUtc { get; init; }

    public DateTime? ScoredAtUtc { get; init; }

    public DateTime? ValidatedAtUtc { get; init; }

    public DateTime LastPlayTimeUtc { get; init; }
}

/// <summary>
/// Full detail for one main-candidate: its pipeline fields plus the joined account identity,
/// the count of participant rows already ingested for its PUUID, and the linked manual
/// <c>SeedRequest</c>. All three linked pieces are optional.
/// </summary>
public sealed record CandidateDetailReadModel
{
    public Guid Id { get; init; }

    public string PlatformId { get; init; } = string.Empty;

    public string Puuid { get; init; } = string.Empty;

    public string? GameName { get; init; }

    public string? TagLine { get; init; }

    public int ChampionId { get; init; }

    public long ChampionPoints { get; init; }

    public int ChampionRankInMasteryTop { get; init; }

    public double Score { get; init; }

    public MainCandidateStatus Status { get; init; }

    public DateTime DiscoveredAtUtc { get; init; }

    public DateTime? ScoredAtUtc { get; init; }

    public DateTime? ValidatedAtUtc { get; init; }

    public DateTime LastPlayTimeUtc { get; init; }

    /// <summary>
    /// <c>MatchParticipant</c> rows recorded for this candidate's PUUID: how many of the account's
    /// games have been ingested.
    /// </summary>
    public long IngestedMatchCount { get; init; }

    /// <summary>
    /// The manual seed request that brought this account in, matched on <c>ResolvedPuuid</c> +
    /// <c>PlatformId</c>; null for a candidate discovered organically.
    /// </summary>
    public SeedRequestReadModel? SeedRequest { get; init; }
}
