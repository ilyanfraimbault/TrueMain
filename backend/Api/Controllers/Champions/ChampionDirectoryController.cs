using Microsoft.AspNetCore.Mvc;
using TrueMain.Http;
using TrueMain.ReadModels.Champions;
using TrueMain.Requests.Champions;
using TrueMain.Services;
using TrueMain.Services.Champions.Directory;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// The champion directory and the meta reads built on the same aggregates: the listing, the tier
/// list, the homepage overview and one champion's cross-patch trend. They share a population, a
/// scope vocabulary and the cached entry underneath, so they never disagree.
/// </summary>
public sealed class ChampionDirectoryController(
    IChampionSummariesQueryService summariesQueryService,
    ChampionTierListQueryService tierListQueryService,
    ChampionOverviewQueryService overviewQueryService,
    ChampionTrendQueryService trendQueryService,
    ChampionDirectoryQueryService directoryQueryService) : ChampionsControllerBase
{
    private const int DefaultOverviewLimit = 8;
    private const int MaxOverviewLimit = 20;
    private const int DefaultDirectoryPageSize = 50;
    private const int MaxDirectoryPageSize = 100;

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ChampionSummaryReadModel>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ChampionSummaryReadModel>>> ListChampionsAsync(
        [FromQuery] string? patch,
        [FromQuery] string? eloBracket,
        [FromQuery] bool truemainsOnly = true,
        CancellationToken ct = default)
    {
        var normalizedPatch = PatchParameter.Normalize(patch);
        if (!this.TryNormalizeOptionalEloBracket(eloBracket, out var normalizedBracket, out var bracketProblem))
        {
            return bracketProblem;
        }

        var result = await summariesQueryService.GetAllSummariesAsync(
            normalizedPatch, normalizedBracket, truemainsOnly, ct);
        return Ok(result.Summaries);
    }

    /// <summary>
    /// One page of the directory: the <c>(champion, position)</c> lines of <c>GET /champions</c>,
    /// narrowed to a lane and/or a champion, sorted (pick rate descending by default) and paged, with
    /// the filtered total and the resolved patch. The bare array stays for consumers that want every
    /// line. A bad lane or elo is a 400; an unknown sort or order falls back to the default.
    /// </summary>
    [HttpGet("directory")]
    [ProducesResponseType(typeof(ChampionDirectoryPageReadModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionDirectoryPageReadModel>> GetDirectoryPageAsync(
        [FromQuery] ChampionDirectoryQuery query,
        CancellationToken ct = default)
    {
        if (!this.TryNormalizeOptionalPosition(query.Position, out var normalizedPosition, out var problem))
        {
            return problem;
        }

        if (!this.TryNormalizeOptionalEloBracket(query.EloBracket, out var normalizedBracket, out var bracketProblem))
        {
            return bracketProblem;
        }

        ChampionDirectoryOrdering.TryParseSort(query.Sort, out var sort);
        var request = new ChampionDirectoryRequest(
            Patch: PatchParameter.Normalize(query.Patch),
            EloBracket: normalizedBracket,
            TruemainsOnly: query.TruemainsOnly ?? true,
            Position: normalizedPosition,
            ChampionId: query.ChampionId,
            Sort: sort,
            Descending: ChampionDirectoryOrdering.IsDescending(query.Order),
            Paging: new PageRequest(query.Page, query.PageSize).Normalize(DefaultDirectoryPageSize, MaxDirectoryPageSize));

        return Ok(await directoryQueryService.GetPageAsync(request, ct));
    }

    /// <summary>
    /// Tier list for a patch: <c>(champion, position)</c> rows bucketed into S to D, tiered per
    /// position. <paramref name="patch"/> defaults to the active patch; <paramref name="position"/>
    /// narrows to a single lane (an unrecognised one is a 400). Always 200, possibly with no groups.
    /// </summary>
    [HttpGet("tierlist")]
    [ProducesResponseType(typeof(ChampionTierListReadModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionTierListReadModel>> GetTierListAsync(
        [FromQuery] string? patch,
        [FromQuery] string? position,
        [FromQuery] string? eloBracket,
        [FromQuery] bool truemainsOnly = true,
        CancellationToken ct = default)
    {
        if (!this.TryNormalizeOptionalPosition(position, out var normalizedPosition, out var problem))
        {
            return problem;
        }

        var normalizedPatch = PatchParameter.Normalize(patch);
        if (!this.TryNormalizeOptionalEloBracket(eloBracket, out var normalizedBracket, out var bracketProblem))
        {
            return bracketProblem;
        }

        var tierList = await tierListQueryService.GetTierListAsync(
            normalizedPatch, normalizedPosition, normalizedBracket, truemainsOnly, ct);
        return Ok(tierList);
    }

    /// <summary>
    /// Homepage-sized snapshot: the games-analyzed total plus a short, pre-sorted slice of the active
    /// patch's strongest rows, unfiltered. <paramref name="limit"/> is clamped to <c>[1, 20]</c>,
    /// default 8. Reads the cached entry of an unqualified <c>GET /champions</c>, so the two never
    /// disagree and the homepage costs no second aggregate computation.
    /// </summary>
    [HttpGet("overview")]
    [ProducesResponseType(typeof(ChampionOverviewReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<ChampionOverviewReadModel>> GetOverviewAsync(
        [FromQuery] int? limit,
        CancellationToken ct = default)
    {
        var clampedLimit = Math.Clamp(limit ?? DefaultOverviewLimit, 1, MaxOverviewLimit);
        var overview = await overviewQueryService.GetOverviewAsync(clampedLimit, ct);
        return Ok(overview);
    }

    /// <summary>
    /// Win-rate and pick-rate evolution across the last five patches for a champion on a single
    /// position. Cross-patch: it takes no patch filter. Read from the light per-patch record, which
    /// honours the optional <paramref name="eloBracket"/> (a bad one is a 400). Always 200, possibly
    /// with an empty series, so the chart renders its own "not enough data" state.
    /// </summary>
    [HttpGet("{championId:int}/trend")]
    [ProducesResponseType(typeof(ChampionTrendReadModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionTrendReadModel>> GetChampionTrendAsync(
        int championId,
        [FromQuery] string? position,
        [FromQuery] string? eloBracket,
        [FromQuery] bool truemainsOnly = true,
        CancellationToken ct = default)
    {
        if (!this.TryParseChampionScope(
                championId,
                position,
                patch: null,
                eloBracket,
                PositionRule.DominantByDefault,
                out var scope,
                out var problem,
                truemainsOnly ? ChampionPopulation.Truemains : ChampionPopulation.Everyone))
        {
            return problem;
        }

        return Ok(await trendQueryService.GetTrendAsync(scope, ct));
    }
}
