using Microsoft.AspNetCore.Mvc;
using TrueMain.ReadModels.Champions;
using TrueMain.Http;
using TrueMain.Services.Champions.Builds;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// The situational build context, on its own controller because it shares no parameter with its
/// neighbours (no rank, population or opponent) and reads a table none of them touch.
/// </summary>
public sealed class ChampionItemContextController(
    ChampionItemContextQueryService itemContextQueryService) : ChampionsControllerBase
{
    /// <summary>
    /// The situational build context of a champion at a position: for every item its builds reach,
    /// whether it is core, situational or a preference, and the draft situations that measurably move
    /// a situational one, each with its rates and sample.
    /// <para>
    /// No <c>eloBracket</c> or <c>truemainsOnly</c>: the verdicts carry no rank dimension (splitting
    /// by rank starves the situation buckets), so either would silently do nothing; the response
    /// carries <c>allRanks</c> instead. No <c>opponentChampionId</c> either: the verdicts are not
    /// folded per opponent.
    /// </para>
    /// <para>
    /// <paramref name="patch"/> is optional: omitted, the newest patch with verdicts is served. A
    /// slice with no verdicts returns an empty list, not a 404.
    /// </para>
    /// </summary>
    [HttpGet("{championId:int}/item-context")]
    [ProducesResponseType(typeof(ChampionItemContextResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionItemContextResponse>> GetChampionItemContextAsync(
        int championId,
        [FromQuery] string? position,
        [FromQuery] string? patch,
        CancellationToken ct = default)
    {
        if (!this.TryParseChampionScope(
                championId, position, patch, eloBracket: null, PositionRule.Required, out var scope, out var problem))
        {
            return problem;
        }

        return Ok(await itemContextQueryService.GetAsync(scope, ct));
    }
}
