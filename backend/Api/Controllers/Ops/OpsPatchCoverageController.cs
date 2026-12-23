using Microsoft.AspNetCore.Mvc;
using TrueMain.ReadModels.Ops;
using TrueMain.Services;

namespace TrueMain.Controllers.Ops;

/// <summary>
/// Whether the aggregates cover the patch the site is serving: per-scope coverage against the
/// sample floors the champion directory applies, so an operator can tell "no data yet" apart
/// from "a fold is stuck".
/// </summary>
public sealed class OpsPatchCoverageController(
    WarmCachedRead<PatchCoverageReadModel> patchCoverageQueryService) : OpsControllerBase
{
    /// <summary>
    /// Whether the patches the public surfaces read are servable: per patch, matches and participants
    /// ingested by game date, how many <c>(champion, lane)</c> lines have an aggregate and how many
    /// clear the directory's games floor, which lines are below it, and each fold's coverage and
    /// freshness. Its own endpoint because the grouped scans hit tables with no index on their patch
    /// column: affordable behind an explicit navigation, not on a page that loads on login.
    /// </summary>
    [HttpGet("patch-coverage")]
    [ProducesResponseType(typeof(PatchCoverageReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<PatchCoverageReadModel>> GetPatchCoverageAsync(CancellationToken ct = default)
    {
        var readModel = await patchCoverageQueryService.GetAsync(ct);
        return Ok(readModel);
    }
}
