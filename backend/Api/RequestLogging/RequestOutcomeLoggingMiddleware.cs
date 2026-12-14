using System.Diagnostics;
using Observability.Logging;

namespace TrueMain.RequestLogging;

/// <summary>
/// Logs the requests that went wrong (a 5xx answer, or a client that gave up) with the method,
/// path, status, duration and traceId an operator needs to find them.
/// </summary>
/// <remarks>
/// <para>
/// The outermost middleware, ahead of the exception handler, so it sees the final status, including
/// the 500 that handler writes. The handler's log line carries the exception; this row carries the
/// request, and the traceId ties the two.
/// </para>
/// <para>
/// Successful and 4xx requests are not logged: the ops logs are signal-only, and 429s are rolled up
/// per visitor by the rate-limit recorder.
/// </para>
/// <para>
/// The traceId is <c>HttpContext.TraceIdentifier</c>, the value ProblemDetails returns to the
/// client, not the W3C activity id.
/// </para>
/// </remarks>
public sealed class RequestOutcomeLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestOutcomeLoggingMiddleware> logger)
{
    private const string ReadinessPath = "/readyz";

    public async Task InvokeAsync(HttpContext context)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var threw = false;
        try
        {
            await next(context);
        }
        catch
        {
            threw = true;
            throw;
        }
        finally
        {
            Report(context, threw, (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);
        }
    }

    private void Report(HttpContext context, bool threw, long durationMs)
    {
        var request = context.Request;
        var method = LogValue.SingleLine(request.Method);
        var path = LogValue.SingleLine(request.Path.Value + request.QueryString.Value);

        if (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning(
                OpsEvents.RequestAborted,
                "{RequestMethod} {RequestPath} was abandoned by the client after {DurationMs} ms (trace {TraceId})",
                method,
                path,
                durationMs,
                context.TraceIdentifier);
            return;
        }

        // An exception that escaped every handler still reaches the client as a 500
        // when nothing was written yet, even though the response object says 200.
        var statusCode = threw && !context.Response.HasStarted
            ? StatusCodes.Status500InternalServerError
            : context.Response.StatusCode;
        if (statusCode < StatusCodes.Status500InternalServerError)
        {
            return;
        }

        // Web polls readiness and reports a failure itself, as the visitor sees it. A 503 here is also
        // the normal answer while the first warm pass runs.
        if (request.Path.Equals(ReadinessPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        logger.LogError(
            OpsEvents.RequestFailed,
            "{RequestMethod} {RequestPath} answered {StatusCode} in {DurationMs} ms (trace {TraceId})",
            method,
            path,
            statusCode,
            durationMs,
            context.TraceIdentifier);
    }
}
