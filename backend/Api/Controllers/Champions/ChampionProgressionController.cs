using Microsoft.AspNetCore.Mvc;
using TrueMain.Http;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Progression;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// How a champion's game unfolds rather than how it ends: win rate against game length. Reads the
/// timeline side of a match, scoped by champion + position + scope.
/// </summary>
public sealed class ChampionProgressionController(
    ChampionScalingQueryService scalingQueryService) : ChampionsControllerBase
{
    /// <summary>
    /// How a champion's win rate scales with game length at a position: win rate by duration bucket
    /// plus a scaling index (long-game minus short-game win rate; positive = scales late).
    /// <paramref name="position"/> is required; an unrecognised one is a 400. Always 200; buckets
    /// below the sample floor are dropped.
    /// </summary>
    [HttpGet("{championId:int}/scaling")]
    [ProducesResponseType(typeof(ChampionScalingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionScalingResponse>> GetChampionScalingAsync(
        int championId,
        [FromQuery] string? position,
        [FromQuery] string? patch,
        [FromQuery] string? eloBracket,
        CancellationToken ct = default)
    {
        if (!this.TryParseChampionScope(
                championId, position, patch, eloBracket, PositionRule.Required, out var scope, out var problem))
        {
            return problem;
        }

        return Ok(await scalingQueryService.GetAsync(scope, ct));
    }
}
