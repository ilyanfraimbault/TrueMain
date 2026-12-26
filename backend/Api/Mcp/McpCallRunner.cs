using System.Diagnostics;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using TrueMain.Options;

namespace TrueMain.Mcp;

/// <summary>
/// Runs every tool call: a deadline, a cap on concurrent calls so a session cannot crowd out the
/// site, one log line, and an answer the calling session can act on. A refusal is returned rather than thrown:
/// the SDK logs a thrown one as a server error, and a caller's typo is not one.
/// </summary>
public sealed class McpCallRunner(IOptions<McpOptions> options, ILogger<McpCallRunner> logger) : IDisposable
{
    public const int MaxConcurrentCalls = 2;

    private readonly SemaphoreSlim _slots = new(MaxConcurrentCalls);

    public async Task<CallToolResult> RunAsync(
        string tool,
        Func<CancellationToken, Task<string>> read,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var outcome = "failed";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
        var entered = false;
        try
        {
            await _slots.WaitAsync(deadline.Token);
            entered = true;
            var answer = await read(deadline.Token);
            outcome = "ok";
            return Answer(answer, isError: false);
        }
        catch (McpQueryException exception)
        {
            outcome = "refused";
            return Answer(exception.Message, isError: true);
        }
        catch (Exception) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            outcome = "timed out";
            return Answer($"Stopped after {options.Value.TimeoutSeconds} s.", isError: true);
        }
        finally
        {
            if (entered)
            {
                _slots.Release();
            }

            logger.LogInformation("MCP call {Tool} {Outcome} in {ElapsedMs} ms",
                tool, outcome, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    public void Dispose() => _slots.Dispose();

    private static CallToolResult Answer(string text, bool isError)
        => new() { IsError = isError, Content = [new TextContentBlock { Text = text }] };
}
