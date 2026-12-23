using Microsoft.AspNetCore.Mvc;
using TrueMain.Services;

namespace TrueMain.Http;

/// <summary>The one mapping from a <see cref="CommandOutcome{T}"/> to the HTTP answer of an ops write.</summary>
internal static class CommandOutcomeResults
{
    /// <summary>
    /// <see cref="CommandStatus.Ok"/> answers <paramref name="onOk"/> (a 200 with the value when
    /// omitted); <see cref="CommandStatus.Invalid"/> a 400 validation problem;
    /// <see cref="CommandStatus.NotFound"/> a 404, carrying the error as its detail when there is
    /// one; <see cref="CommandStatus.Conflict"/> a 409 problem.
    /// </summary>
    public static ActionResult ToActionResult<T>(
        this CommandOutcome<T> outcome,
        ControllerBase controller,
        Func<T, ActionResult>? onOk = null) => outcome.Status switch
        {
            CommandStatus.Ok => onOk is null ? controller.Ok(outcome.Value) : onOk(outcome.Value!),
            CommandStatus.Invalid => controller.ValidationProblem(outcome.Error),
            CommandStatus.NotFound when outcome.Error is null => controller.NotFound(),
            CommandStatus.NotFound => controller.Problem(outcome.Error, statusCode: StatusCodes.Status404NotFound),
            _ => controller.Problem(outcome.Error, statusCode: StatusCodes.Status409Conflict),
        };
}
