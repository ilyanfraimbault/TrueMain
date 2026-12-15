namespace Observability.Logging;

/// <summary>
/// Where the observability writers report their own failures: stderr, never the logging pipeline
/// they belong to, which could recurse or be the very thing that is down.
/// </summary>
internal static class SinkErrors
{
    public static void Report(string message)
    {
        try
        {
            Console.Error.WriteLine(message);
        }
        catch
        {
            // Nothing safe left to do.
        }
    }
}
