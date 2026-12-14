using Microsoft.AspNetCore.Mvc;
using TrueMain.Http;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Mains;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// A Riot account measured side by side against the champion's tracked mains. Alone on its
/// controller because its input is an account rather than a scope, and it has to keep "malformed
/// Riot ID" (a 400) apart from "a Riot ID we hold no row for" (a 200 with a reason code).
/// </summary>
public sealed class ChampionMainsComparisonController(
    ChampionMainsComparisonQueryService mainsComparisonQueryService) : ChampionsControllerBase
{
    /// <summary>
    /// Head-to-head between a Riot account and this champion's mains: win rate, KDA, CS/min and gold
    /// over the same queue, patch and lane scope. <paramref name="account"/> is the required Riot ID
    /// as typed (<c>Name#TAG</c>, or the <c>Name-TAG</c> slug). <paramref name="main"/> narrows the
    /// right-hand column to one tracked account; omitted, it aggregates every tracked main.
    /// <list type="bullet">
    /// <item>A malformed Riot ID is a <b>400</b>: bad input, not an answer about a player.</item>
    /// <item>A well-formed Riot ID we hold no row for is a <b>200</b> carrying <c>UNKNOWN_ACCOUNT</c>
    /// (or <c>UNKNOWN_TARGET</c> for <paramref name="main"/>): there is no on-demand Riot fetch, so
    /// this is a normal answer.</item>
    /// </list>
    /// A sample below the floor comes back as <c>INSUFFICIENT_SAMPLE</c> with both columns populated.
    /// </summary>
    [HttpGet("{championId:int}/mains-comparison")]
    [ProducesResponseType(typeof(ChampionMainsComparisonResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChampionMainsComparisonResponse>> GetChampionMainsComparisonAsync(
        int championId,
        [FromQuery] string? account,
        [FromQuery] string? main,
        [FromQuery] string? position,
        [FromQuery] string? patch,
        CancellationToken ct = default)
    {
        // Validated here so the "we don't track this account yet" state never fires on a typo, with the
        // parser the service resolves with, so the two agree on what they accept.
        if (!this.TryRequireRiotId(account, nameof(account), out var accountProblem))
        {
            return accountProblem;
        }

        if (!this.TryValidateOptionalRiotId(main, nameof(main), out var mainProblem))
        {
            return mainProblem;
        }

        if (!this.TryParseChampionScope(
                championId, position, patch, eloBracket: null, PositionRule.EveryByDefault, out var scope, out var problem))
        {
            return problem;
        }

        return Ok(await mainsComparisonQueryService.GetAsync(scope, account, main, ct));
    }
}
