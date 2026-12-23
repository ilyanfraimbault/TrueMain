using Core.Lol.Identifiers;
using Microsoft.AspNetCore.Mvc;
using TrueMain.Http;
using TrueMain.ReadModels.Ops;
using TrueMain.Requests.Ops;
using TrueMain.Services;
using TrueMain.Services.Ops.Accounts;

namespace TrueMain.Controllers.Ops;

/// <summary>
/// The accounts surface: the freshness batch a seeder checks first, the seed request and its
/// status, and the per-account explorer. Kept apart from the read-only panels because seeding writes.
/// </summary>
public sealed class OpsAccountsController(
    ISeedRequestService seedRequestService,
    SeedRequestQueryService seedRequestQueryService,
    AccountExplorerQueryService accountExplorerQueryService,
    AccountFreshnessQueryService accountFreshnessQueryService) : OpsControllerBase
{
    /// <summary>
    /// Bulk counterpart to <c>GET accounts/{nameTag}</c>: for each Riot ID, whether we track it,
    /// whether it is still usable, and when we last ingested it.
    /// <para>
    /// A POST because the input is a list; it is a read. It spares batch callers the account
    /// explorer, which traces one Riot ID through the whole pipeline and is far too heavy to loop.
    /// Capped at <see cref="AccountFreshnessRequest.BatchLimit"/> entries per request so the query
    /// stays bounded.
    /// </para>
    /// 400 for an entry missing a gameName/platformId, an unknown platform route, or a batch over the limit.
    /// </summary>
    [HttpPost("accounts/freshness")]
    [ProducesResponseType(typeof(AccountFreshnessResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AccountFreshnessResponse>> GetAccountFreshnessAsync(
        [FromBody] AccountFreshnessRequest request,
        CancellationToken ct = default)
    {
        var entries = request.Accounts ?? [];
        if (entries.Count == 0)
        {
            return Ok(new AccountFreshnessResponse());
        }

        if (entries.Count > AccountFreshnessRequest.BatchLimit)
        {
            return ValidationProblem(
                $"accounts holds {entries.Count} entries; at most "
                + $"{AccountFreshnessRequest.BatchLimit} per request. Send several batches.");
        }

        var queries = new List<AccountFreshnessQuery>(entries.Count);
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.GameName) || string.IsNullOrWhiteSpace(entry.PlatformId))
            {
                return ValidationProblem("every entry needs a gameName and a platformId.");
            }

            if (!PlatformId.TryParse(entry.PlatformId.Trim(), out var platform))
            {
                return ValidationProblem(PlatformParameter.InvalidMessage("platformId", entry.PlatformId));
            }

            queries.Add(new AccountFreshnessQuery(
                entry.GameName.Trim(), (entry.TagLine ?? string.Empty).Trim(), platform.Value));
        }

        var accounts = await accountFreshnessQueryService.GetAsync(queries, ct);
        return Ok(new AccountFreshnessResponse { Accounts = accounts });
    }

    /// <summary>
    /// Seeds a single account into the pipeline by its Riot ID instead of waiting for ladder
    /// Discovery. Records a <c>SeedRequest</c> at <c>Pending</c> and returns 202; the Ingestor's
    /// ManualSeedProcess resolves it later. Idempotent: an existing unprocessed request for the same
    /// Riot ID on the same platform is returned as-is (still a 202). 400 for a missing name/tag or an
    /// unknown platform route.
    /// </summary>
    [HttpPost("accounts/seed")]
    [ProducesResponseType(typeof(SeedRequestAcceptedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SeedRequestAcceptedResponse>> SeedAccountAsync(
        [FromBody] SeedAccountRequest request,
        CancellationToken ct = default)
    {
        var outcome = await seedRequestService.CreateAsync(
            new SeedRequestInput(request.GameName, request.TagLine, request.PlatformId),
            ct);

        // 202 either way: the work is accepted and pending, and the caller polls
        // GET /ops/accounts/seed/{id} for progress.
        return outcome.ToActionResult(this, result => Accepted(new SeedRequestAcceptedResponse
        {
            Id = result.Id,
            Status = result.Status,
            Created = result.Created
        }));
    }

    [HttpGet("accounts/seed/{id:guid}")]
    [ProducesResponseType(typeof(SeedRequestReadModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SeedRequestReadModel>> GetSeedRequestAsync(Guid id, CancellationToken ct = default)
    {
        var readModel = await seedRequestQueryService.GetByIdAsync(id, ct);
        return readModel is null ? NotFound() : Ok(readModel);
    }

    /// <summary>
    /// Manual seed ("add a main") requests, newest first, paged.
    /// <paramref name="status"/> is an exact <c>SeedRequestStatus</c> name (case-insensitive; unknown
    /// values are ignored) and <paramref name="search"/> a case-insensitive substring of the Riot ID.
    /// </summary>
    /// <remarks>
    /// Paged rather than capped because bulk seeding fills the queue beyond one page, and the
    /// filtered total says how much is left to drain.
    /// </remarks>
    /// <param name="status">
    /// Restrict to a single <c>SeedRequestStatus</c> (Pending/Resolving/Ingested/Failed).
    /// Omit for all.
    /// </param>
    /// <param name="search">Riot ID substring (gameName/tagLine). Omit for none.</param>
    /// <param name="region">Restrict to one PlatformId (e.g. "EUW1"). Omit for all.</param>
    /// <param name="page">1-based page index (backend clamps to ≥ 1).</param>
    /// <param name="pageSize">Rows per page (backend clamps to [1, 100], default 25).</param>
    /// <param name="ct">Request cancellation token.</param>
    [HttpGet("accounts/seed")]
    [ProducesResponseType(typeof(SeedRequestsReadModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SeedRequestsReadModel>> GetSeedRequestsAsync(
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] string? region,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct = default)
    {
        // Unlike `status`, a bad region is rejected rather than ignored: the store matches it exactly,
        // so a typo would read as "no requests in this region".
        if (!this.TryNormalizeOptionalPlatform(region, nameof(region), out var platformId, out var regionProblem))
        {
            return regionProblem;
        }

        var readModel = await seedRequestQueryService.GetPageAsync(
            status, search, platformId, new PageRequest(page, pageSize), ct);
        return Ok(readModel);
    }

    /// <summary>
    /// Traces one Riot ID through the whole pipeline: identity and refresh state, the
    /// match-ingestion lease, the candidate funnel, the analysed mains and the rank history.
    /// Database-only: the API holds no Riot client, so this never resolves a Riot ID the pipeline has
    /// not recorded.
    /// <para>
    /// Declared after the literal <c>accounts/seed</c> routes; literal segments outrank the
    /// <c>{nameTag}</c> parameter, so those keep resolving to the seed endpoints.
    /// </para>
    /// </summary>
    /// <param name="nameTag">
    /// The Riot ID, as typed (<c>Name#TAG</c>, percent-encoded) or in the public routes' slug form
    /// (<c>Name-TAG</c>). 400 when it parses as neither.
    /// </param>
    /// <param name="region">
    /// Restrict the search to one platform (e.g. "EUW1"). Omit to search every region: a Riot ID is
    /// only unique within a routing region. 400 on an unknown platform rather than a false
    /// "never discovered".
    /// </param>
    /// <param name="ct">Request cancellation token.</param>
    [HttpGet("accounts/{nameTag}")]
    [ProducesResponseType(typeof(AccountExplorerReadModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AccountExplorerReadModel>> GetAccountExplorerAsync(
        string nameTag,
        [FromQuery] string? region,
        CancellationToken ct = default)
    {
        if (!this.TryParseRiotId(nameTag, nameof(nameTag), out var parsed, out var nameTagProblem))
        {
            return nameTagProblem;
        }

        if (!this.TryNormalizeOptionalPlatform(region, nameof(region), out var platformId, out var regionProblem))
        {
            return regionProblem;
        }

        // No 404: an unknown Riot ID is a state this endpoint exists to report,
        // and a 404 would render in the admin as a failure rather than an answer.
        var readModel = await accountExplorerQueryService.GetAsync(
            parsed.GameName, parsed.TagLine, platformId, ct);

        return Ok(readModel);
    }
}
