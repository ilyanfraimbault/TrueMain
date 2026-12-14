using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TrueMain.Http;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Synergies;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// Who this champion plays well beside: duo partners ranked by how far the pair's win rate lands
/// above what the two champions' individual rates predicted, and the third picks completing a
/// chosen duo, off the same expected-win-rate model.
/// </summary>
public sealed class ChampionSynergiesController(
    IChampionSynergyQueryService synergyQueryService) : ChampionsControllerBase
{
    /// <summary>
    /// Best duo partners for a champion at a position, ranked by synergy: how far the pair's win rate
    /// lands from what the two individual win rates predicted. <paramref name="position"/> is
    /// required, <paramref name="partnerPosition"/> narrows to one partner lane; an unrecognised value
    /// is a 400. Always 200: a champion too thin for an expected win rate returns no entries, and the
    /// echoed <c>minGames</c> / <c>championGames</c> say why.
    /// </summary>
    [HttpGet("{championId:int}/synergies")]
    [ProducesResponseType(typeof(ChampionSynergiesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionSynergiesResponse>> GetChampionSynergiesAsync(
        int championId,
        [FromQuery] string? position,
        [FromQuery] string? partnerPosition,
        [FromQuery] string? patch,
        [FromQuery] string? eloBracket,
        CancellationToken ct = default)
    {
        if (!this.TryParseChampionScope(
                championId, position, patch, eloBracket, PositionRule.Required, out var scope, out var problem))
        {
            return problem;
        }

        if (!this.TryNormalizeOptionalPosition(partnerPosition, out var normalizedPartnerPosition, out var partnerProblem))
        {
            return partnerProblem;
        }

        return Ok(await synergyQueryService.GetSynergiesAsync(scope, normalizedPartnerPosition, ct));
    }

    /// <summary>
    /// Third picks for an already-chosen duo, over the games this champion and
    /// <paramref name="partner"/> played together: the teammates whose trio over- or under-performed
    /// all three individual win rates. All three parameters are required; an unrecognised position is
    /// a 400. Always 200: an empty list is the normal answer for a rarely played duo, and the duo's
    /// own game count says so.
    /// </summary>
    [HttpGet("{championId:int}/synergies/trios")]
    [ProducesResponseType(typeof(ChampionTrioSynergiesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionTrioSynergiesResponse>> GetChampionTrioSynergiesAsync(
        int championId,
        [FromQuery] string? position,
        [FromQuery][Range(1, int.MaxValue)] int partner,
        [FromQuery] string? partnerPosition,
        [FromQuery] string? patch,
        [FromQuery] string? eloBracket,
        CancellationToken ct = default)
    {
        if (!this.TryParseChampionScope(
                championId, position, patch, eloBracket, PositionRule.Required, out var scope, out var problem))
        {
            return problem;
        }

        if (!this.TryRequirePosition(partnerPosition, out var normalizedPartnerPosition, out var partnerProblem))
        {
            return partnerProblem;
        }

        // One team cannot field two players in a lane, so this would always return an empty list.
        if (string.Equals(scope.Position, normalizedPartnerPosition, StringComparison.Ordinal))
        {
            return ValidationProblem("partnerPosition must differ from position — teammates play different lanes.");
        }

        return Ok(await synergyQueryService.GetTrioSynergiesAsync(scope, partner, normalizedPartnerPosition, ct));
    }
}
