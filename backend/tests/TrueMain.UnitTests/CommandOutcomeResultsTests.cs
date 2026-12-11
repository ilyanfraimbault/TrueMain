using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using TrueMain.Http;
using TrueMain.Services;

namespace TrueMain.UnitTests;

/// <summary>
/// The one mapping every ops write answers with: a 200 (or the action's own success), a 400
/// validation problem, a bare 404 or one carrying its detail, and a 409 problem.
/// </summary>
public sealed class CommandOutcomeResultsTests
{
    private sealed class Probe : ControllerBase;

    private static Probe NewController()
    {
        var services = new ServiceCollection();
        services.AddControllers();
        return new Probe
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() },
            },
        };
    }

    [Fact]
    public void Ok_AnswersTheValue()
    {
        var result = CommandOutcome.Ok("done").ToActionResult(NewController());

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be("done");
    }

    [Fact]
    public void Ok_AnswersTheActionsOwnSuccess()
    {
        var result = CommandOutcome.Ok(7).ToActionResult(NewController(), _ => new NoContentResult());

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public void Invalid_AnswersAValidationProblem()
    {
        CommandOutcome<string> outcome = CommandOutcome.Invalid("name is required.");

        var problem = outcome.ToActionResult(NewController()).Should().BeAssignableTo<ObjectResult>().Subject;

        problem.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        problem.Value.Should().BeOfType<ValidationProblemDetails>().Which.Detail.Should().Be("name is required.");
    }

    [Fact]
    public void NotFound_WithoutError_AnswersABare404()
    {
        CommandOutcome<string> outcome = CommandOutcome.NotFound();

        outcome.ToActionResult(NewController()).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public void NotFound_WithError_AnswersA404Problem()
    {
        CommandOutcome<string> outcome = CommandOutcome.NotFound("No such run.");

        var problem = outcome.ToActionResult(NewController()).Should().BeOfType<ObjectResult>().Subject;

        problem.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        problem.Value.Should().BeOfType<ProblemDetails>().Which.Detail.Should().Be("No such run.");
    }

    [Fact]
    public void Conflict_AnswersA409Problem()
    {
        CommandOutcome<string> outcome = CommandOutcome.Conflict("Already resolved.");

        var problem = outcome.ToActionResult(NewController()).Should().BeOfType<ObjectResult>().Subject;

        problem.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        problem.Value.Should().BeOfType<ProblemDetails>().Which.Detail.Should().Be("Already resolved.");
    }
}
