using Microsoft.AspNetCore.Mvc;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Database;

namespace TrueMain.Controllers.Ops;

/// <summary>
/// What the database weighs: per-table sizes now, and the stored history behind them with its
/// forecast.
/// </summary>
public sealed class OpsDatabaseController(
    TableStatsQueryService tableStatsQueryService,
    DbStorageHistoryQueryService dbStorageHistoryQueryService) : OpsControllerBase
{
    [HttpGet("db/tables")]
    [ProducesResponseType(typeof(IReadOnlyList<TableStatRow>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TableStatRow>>> GetTableStatsAsync(CancellationToken ct = default)
    {
        var rows = await tableStatsQueryService.GetAsync(ct);
        return Ok(rows);
    }

    /// <summary>
    /// Storage growth over the last <paramref name="windowDays"/> days plus the disk-exhaustion
    /// forecast, read entirely from the daily snapshots, unlike <c>db/tables</c>, which scans
    /// <c>pg_catalog</c>. An empty model (not 404) before the first snapshot.
    /// </summary>
    [HttpGet("db/history")]
    [ProducesResponseType(typeof(DbStorageHistoryReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<DbStorageHistoryReadModel>> GetDbStorageHistoryAsync(
        [FromQuery] int? windowDays,
        CancellationToken ct = default)
    {
        var readModel = await dbStorageHistoryQueryService.GetAsync(windowDays, ct);
        return Ok(readModel);
    }
}
