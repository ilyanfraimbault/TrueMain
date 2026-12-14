using Microsoft.AspNetCore.Mvc;
using TrueMain.ReadModels.Champions;
using TrueMain.Requests.Champions;
using TrueMain.Services;
using TrueMain.Services.Champions.Composition;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// The draft-aware build: a recommendation for a (possibly partial) composition, and the games it
/// was computed from. POSTs because the input, up to nine champion/position slots, is too rich for
/// query parameters.
/// </summary>
public sealed class ChampionCompositionBuildController(
    ICompositionRecommendationQueryService compositionRecommendationQueryService,
    TruemainAccountResolver accountResolver) : ChampionsControllerBase
{
    /// <summary>
    /// Build recommendation for a (possibly partial) draft: the player's champion (route) and
    /// position plus the known ally/enemy picks. The composition ranks historical games, never
    /// hard-filters: a sparse draft degrades to the champion's recent games at the position and the
    /// confidence block says so. With a <c>player</c>, only that player's games are sampled; 404 when
    /// we hold no such account.
    /// </summary>
    [HttpPost("{championId:int}/composition-build")]
    [ProducesResponseType(typeof(CompositionBuildResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CompositionBuildResponse>> PostCompositionBuildAsync(
        int championId,
        [FromBody] CompositionBuildRequest request,
        CancellationToken ct = default)
    {
        if (!this.TryBuildCompositionCriteria(championId, request, out var criteria, out var problem))
        {
            return problem;
        }

        var scoped = await ScopeToPlayerAsync(criteria, request.Player, ct);
        if (scoped is null)
        {
            return NotFound();
        }

        return Ok(await compositionRecommendationQueryService.GetAsync(scoped, ct));
    }

    /// <summary>
    /// The games the recommendation for the same draft was computed from, one page at a time, in
    /// selection order. Same body as the recommendation, since the draft identifies the selection; a
    /// separate route because the matchup page refetches the build on every draft edit.
    /// </summary>
    [HttpPost("{championId:int}/composition-build/games")]
    [ProducesResponseType(typeof(CompositionBuildGamesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CompositionBuildGamesResponse>> PostCompositionBuildGamesAsync(
        int championId,
        [FromBody] CompositionBuildRequest request,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 0,
        CancellationToken ct = default)
    {
        if (!this.TryBuildCompositionCriteria(championId, request, out var criteria, out var problem))
        {
            return problem;
        }

        var scoped = await ScopeToPlayerAsync(criteria, request.Player, ct);
        if (scoped is null)
        {
            return NotFound();
        }

        return Ok(await compositionRecommendationQueryService.GetGamesAsync(scoped, new PageRequest(page, pageSize), ct));
    }

    /// <summary>
    /// The criteria narrowed to the request's player; unchanged without one, null when the Riot ID
    /// names no account we hold.
    /// </summary>
    private async Task<CompositionSearchCriteria?> ScopeToPlayerAsync(
        CompositionSearchCriteria criteria,
        string? player,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(player))
        {
            return criteria;
        }

        var account = await accountResolver.ResolveAsync(player, ct);
        return account is null ? null : criteria with { Puuid = account.Puuid };
    }
}
