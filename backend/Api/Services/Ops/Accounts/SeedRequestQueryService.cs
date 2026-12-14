using Data.Entities;
using Data.Ops.Mongo;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.Accounts;

/// <summary>
/// Reads seed requests for the admin "seed by Riot ID" panel. An unknown <c>status</c> filter is
/// ignored rather than an error, unlike the region filter, which the controller rejects: a region
/// typo would read as an empty region rather than a bad request.
/// </summary>
public sealed class SeedRequestQueryService(ISeedRequestStore store)
{
    // As CandidateQueryService, so the two lists on the Candidates page page identically.
    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 100;

    public async Task<SeedRequestReadModel?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var document = await store.GetByIdAsync(id, ct);

        return document is null ? null : ToReadModel(document);
    }

    /// <summary>
    /// One page of seed requests, newest first, with the total matching the same filters: the queue is
    /// fed in bulk, so a capped "recent" read cannot say how much is still pending.
    /// </summary>
    /// <param name="status">
    /// Exact <c>SeedRequestStatus</c> name, case-insensitive; blank or unknown applies no filter.
    /// </param>
    /// <param name="search">
    /// Case-insensitive substring match on gameName or tagLine; blank applies no filter.
    /// </param>
    /// <param name="region">
    /// PlatformId; blank applies no filter. An unparseable value is rejected upstream rather than
    /// ignored, so a typo cannot silently widen the result.
    /// </param>
    /// <param name="paging">The page asked for; normalised against this listing's default and cap.</param>
    /// <param name="ct">Request cancellation token.</param>
    public async Task<SeedRequestsReadModel> GetPageAsync(
        string? status,
        string? search,
        string? region,
        PageRequest paging,
        CancellationToken ct)
    {
        var effective = paging.Normalize(DefaultPageSize, MaxPageSize);

        var statusFilter = TryParseStatus(status, out var parsedStatus)
            ? parsedStatus
            : (SeedRequestStatus?)null;

        var result = await store.GetPageAsync(
            statusFilter,
            search,
            region,
            effective.Skip,
            effective.PageSize,
            ct);

        return new SeedRequestsReadModel
        {
            Requests = result.Requests.Select(ToReadModel).ToList(),
            Total = result.Total,
            Page = effective.Page,
            PageSize = effective.PageSize
        };
    }

    private static bool TryParseStatus(string? status, out SeedRequestStatus parsed)
    {
        parsed = default;
        return !string.IsNullOrWhiteSpace(status)
            && Enum.TryParse(status.Trim(), ignoreCase: true, out parsed)
            && Enum.IsDefined(parsed);
    }

    // Every read of a seed request maps through this, so they return an identical shape.
    internal static SeedRequestReadModel ToReadModel(SeedRequestDocument request)
        => new()
        {
            Id = request.Id,
            GameName = request.GameName,
            TagLine = request.TagLine,
            PlatformId = request.PlatformId,
            Status = request.Status,
            Error = request.Error,
            RequestedAtUtc = request.RequestedAtUtc,
            ProcessedAtUtc = request.ProcessedAtUtc,
            ResolvedPuuid = request.ResolvedPuuid,
            ResolvedRiotAccountId = request.ResolvedRiotAccountId
        };
}
