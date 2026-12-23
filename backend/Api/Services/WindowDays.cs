namespace TrueMain.Services;

/// <summary>The <c>windowDays</c> / <c>days</c> query parameters of the time-windowed reads.</summary>
public static class WindowDays
{
    /// <summary>
    /// The window to read: <paramref name="defaultDays"/> when <paramref name="requested"/> is
    /// missing or below 1, else the request, capped at <paramref name="maxDays"/>.
    /// </summary>
    public static int Resolve(int? requested, int defaultDays, int maxDays)
        => Math.Clamp(requested is > 0 ? requested.Value : defaultDays, 1, maxDays);
}
