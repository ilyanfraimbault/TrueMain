using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TrueMain.Http;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Matchups;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// Lane matchups: who this champion met in lane at a position, and how it fared. A position is
/// always required, since both sides are matched on it.
/// </summary>
public sealed class ChampionMatchupsController(
    ChampionMatchupQueryService matchupQueryService) : ChampionsControllerBase
{
    /// <summary>
    /// Lane matchups for a champion at a position: every lane opponent above the minimum-games floor,
    /// with its head-to-head games, wins and win rate. <paramref name="position"/> is required; an
    /// unrecognised one is a 400. Always 200, possibly with an empty list. With
    /// <paramref name="opponent"/> set, only that head-to-head is returned and the floor drops to one
    /// game; otherwise the frontend slices the best / worst from the list.
    /// </summary>
    [HttpGet("{championId:int}/matchups")]
    [ProducesResponseType(typeof(ChampionMatchupsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionMatchupsResponse>> GetChampionMatchupsAsync(
        int championId,
        [FromQuery] string? position,
        [FromQuery] string? patch,
        [FromQuery] string? eloBracket,
        [FromQuery][Range(1, int.MaxValue)] int? opponent,
        CancellationToken ct = default)
    {
        if (!this.TryParseChampionScope(
                championId, position, patch, eloBracket, PositionRule.Required, out var scope, out var problem))
        {
            return problem;
        }

        return Ok(await matchupQueryService.GetAsync(scope, opponent, ct));
    }
}
