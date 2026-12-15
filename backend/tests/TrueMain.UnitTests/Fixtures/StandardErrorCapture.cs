namespace TrueMain.UnitTests.Fixtures;

/// <summary>
/// Redirects the process-wide <see cref="Console.Error"/> for the lifetime of the instance, so a test
/// can read what an observability writer reported about its own failure. Tests using it belong to
/// <see cref="ConsoleErrorCollection"/>, which keeps them from running beside one another.
/// </summary>
internal sealed class StandardErrorCapture : IDisposable
{
    private readonly TextWriter _original = Console.Error;
    private readonly StringWriter _captured = new();

    // The synchronized wrapper serializes its writes on itself, so reads lock the same object.
    private readonly TextWriter _writer;

    public StandardErrorCapture()
    {
        _writer = TextWriter.Synchronized(_captured);
        Console.SetError(_writer);
    }

    public string Text
    {
        get
        {
            lock (_writer)
            {
                return _captured.ToString();
            }
        }
    }

    /// <summary>Waits until stderr holds <paramref name="fragment"/>, for writers that report from a background loop.</summary>
    public async Task<bool> WaitForAsync(string fragment, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (Text.Contains(fragment, StringComparison.Ordinal))
            {
                return true;
            }

            await Task.Delay(25);
        }

        return Text.Contains(fragment, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        Console.SetError(_original);
        _captured.Dispose();
    }
}
