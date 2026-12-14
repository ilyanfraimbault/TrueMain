using Microsoft.AspNetCore.Mvc;

namespace TrueMain.Controllers.Champions;

/// <summary>
/// Shared shape of every controller under the public <c>/champions</c> prefix: attribute routing,
/// the common route prefix, and the throttling response. Abstract, so MVC never discovers it as a
/// controller. The prefix is one route family split across controllers by resource: each file
/// holds the endpoints that share a question, their parameters and their services.
/// </summary>
[ApiController]
[Route("champions")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public abstract class ChampionsControllerBase : ControllerBase;
