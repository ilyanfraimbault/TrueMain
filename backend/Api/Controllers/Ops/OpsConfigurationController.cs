using Microsoft.AspNetCore.Mvc;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Configuration;

namespace TrueMain.Controllers.Ops;

/// <summary>
/// The configuration in force across the deployed processes, each key tagged as a class default or
/// an override. The one ops read that describes the running processes rather than their data.
/// </summary>
public sealed class OpsConfigurationController(
    EffectiveConfigurationQueryService effectiveConfigurationQueryService) : OpsControllerBase
{
    /// <summary>
    /// What every host is running with: the Api's own options, read live, plus the Ingestor's,
    /// published to Mongo at its boot since the Api cannot introspect another process. No
    /// secret-bearing section is ever included (see <see cref="Observability.Configuration.EffectiveConfigurationCatalog"/>).
    /// </summary>
    [HttpGet("configuration")]
    [ProducesResponseType(typeof(EffectiveConfigurationOverviewReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<EffectiveConfigurationOverviewReadModel>> GetConfigurationAsync(
        CancellationToken ct = default)
    {
        var readModel = await effectiveConfigurationQueryService.GetAsync(ct);
        return Ok(readModel);
    }
}
