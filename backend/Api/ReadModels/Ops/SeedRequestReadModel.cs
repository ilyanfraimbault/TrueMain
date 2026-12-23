using Observability.Ops;
namespace TrueMain.ReadModels.Ops;

/// <summary>
/// A page of seed requests for the admin intake list, newest first. <see cref="Total"/> counts
/// every row matching the active filters, before paging. Paged like <c>CandidatesReadModel</c>,
/// which shares the page.
/// </summary>
public sealed record SeedRequestsReadModel
{
    public IReadOnlyList<SeedRequestReadModel> Requests { get; init; } = [];

    public long Total { get; init; }

    public int Page { get; init; }

    public int PageSize { get; init; }
}

/// <summary>
/// A single "seed by Riot ID" request. The API records it at <c>Pending</c>; the Ingestor's
/// ManualSeedProcess resolves the Riot ID, upserts the account and stamps the terminal state.
/// <see cref="Error"/> is set when <see cref="Status"/> is "Failed"; the resolved ids once ingested.
/// </summary>
public sealed record SeedRequestReadModel
{
    public Guid Id { get; init; }

    public string GameName { get; init; } = string.Empty;

    public string TagLine { get; init; } = string.Empty;

    public string PlatformId { get; init; } = string.Empty;

    public SeedRequestStatus Status { get; init; }

    public string? Error { get; init; }

    public DateTime RequestedAtUtc { get; init; }

    public DateTime? ProcessedAtUtc { get; init; }

    public string? ResolvedPuuid { get; init; }

    public Guid? ResolvedRiotAccountId { get; init; }
}
