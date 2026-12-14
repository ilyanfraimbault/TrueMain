using Microsoft.AspNetCore.Mvc;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Diagnostics;

namespace TrueMain.Controllers.Ops;

/// <summary>
/// How fast the ops API itself answers: the latency the Api measured on every ops route.
/// </summary>
public sealed class OpsRequestLatencyController(RequestLatencyQueryService queryService) : OpsControllerBase
{
    /// <summary>
    /// Per ops route over the window: request count, p50/p95 (estimated from fixed buckets),
    /// mean, max, timeouts and 5xx, and a p95 sparkline — slowest p95 first.
    /// </summary>
    /// <param name="window">Relative window: <c>24h</c> (default) or <c>7d</c>.</param>
    /// <param name="ct">Request cancellation token.</param>
    [HttpGet("request-latency")]
    [ProducesResponseType(typeof(RequestLatencyReadModel), StatusCodes.Status200OK)]
    public async Task<ActionResult<RequestLatencyReadModel>> GetRequestLatencyAsync(
        [FromQuery] string? window,
        CancellationToken ct = default)
        => Ok(await queryService.GetAsync(window, ct));
}
