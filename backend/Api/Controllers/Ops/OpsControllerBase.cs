using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TrueMain.Authentication;

namespace TrueMain.Controllers.Ops;

/// <summary>
/// Shared shape of every controller under <c>/ops</c>: attribute routing, the route prefix, the
/// API-key scheme guarding it, and the 401 and 429 any of them can return. Abstract, so MVC never
/// discovers it as a controller.
/// </summary>
/// <remarks>
/// The authorization attribute lives here so an ops endpoint is authenticated by construction: a
/// controller that forgot it would expose operational data, and no route table would show it.
/// </remarks>
[ApiController]
[Route("ops")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.Scheme)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
public abstract class OpsControllerBase : ControllerBase;
