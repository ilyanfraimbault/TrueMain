namespace TrueMain.RequestLogging;

/// <summary>
/// Keeps a request-supplied value on one log line. The console provider writes plain text, so a CR
/// or LF inside a logged value would start a forged entry in the container log.
/// </summary>
public static class LogValue
{
    public static string? SingleLine(string? value) =>
        value?.Replace("\r", string.Empty).Replace("\n", string.Empty);
}
