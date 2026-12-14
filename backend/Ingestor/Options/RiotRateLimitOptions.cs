using System.ComponentModel.DataAnnotations;
using Data.Pipeline;

namespace Ingestor.Options;

/// <summary>
/// Pacing of outbound Riot API calls. Riot enforces its application limit per routing value
/// (<c>europe</c>, <c>americas</c>, <c>asia</c> for the regional APIs, <c>euw1</c>, <c>kr</c>, <c>na1</c>
/// for the platform ones), so the limiter keeps one budget per routing value.
/// </summary>
public class RiotRateLimitOptions
{
    public const string SectionName = "RiotRateLimit";

    /// <summary>Whether outbound calls wait for a permit. Disabled, nothing paces calls and 429s are discovered by taking them.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Application limits assumed before Riot has advertised any, in Riot's own header
    /// format ("requests:seconds,requests:seconds"). The default is the personal-key
    /// allowance; a production key advertises its own numbers on the first response and
    /// the limiter adopts them without a deploy.
    /// </summary>
    public string AppLimits { get; set; } = "20:1,100:120";

    /// <summary>
    /// Whether the per-endpoint method limits Riot advertises are enforced alongside the
    /// application limit. There is no configured default for them: a method budget is
    /// only ever learned from a response header.
    /// </summary>
    public bool EnforceMethodLimits { get; set; } = true;

    /// <summary>
    /// Fraction of every window held back (0.05 = use 95% of the advertised limit).
    /// Riot counts requests we cannot see — a retry that never reached this handler, a
    /// second process sharing the key — and its windows are fixed where ours are sliding,
    /// so spending the last permit of a window is what turns a small mismatch into a 429.
    /// </summary>
    [Range(0d, 0.5, MaximumIsExclusive = true)]
    public double SafetyHeadroom { get; set; } = 0.05;

    /// <summary>
    /// Penalty applied to a bucket when Riot answers 429 without a <c>Retry-After</c>
    /// header, in seconds.
    /// </summary>
    [Range(1, 600)]
    public int DefaultRetryAfterSeconds { get; set; } = 5;

    /// <summary>
    /// Longest a single call may wait for a permit, in seconds. Also added to the Riot clients'
    /// <c>HttpClient.Timeout</c>, which has to cover the wait and the resilience pipeline beneath it.
    /// </summary>
    /// <remarks>
    /// The default covers a ten-minute window, the longest a production key advertises. A longer wait means
    /// our model of the budget and Riot's have diverged; the call proceeds, takes a 429 if it was wrong, and
    /// the response's count headers resynchronise the window, where an unbounded wait would stall the pipeline.
    /// </remarks>
    [Range(1, 3600)]
    public int MaxPermitWaitSeconds { get; set; } = 600;

    /// <summary>
    /// Fraction of every application window on a regional route (<c>americas</c>, <c>europe</c>,
    /// <c>asia</c>, <c>sea</c>) held back for a caller, by process name, while that caller is active. Keeps
    /// the permanent match-fetch workers from starving the cadenced processes on those routes. An idle
    /// reservation holds nothing.
    /// </summary>
    /// <remarks>
    /// Binding adds to these defaults rather than replacing them; set a caller to 0 to drop its reservation.
    /// </remarks>
    public Dictionary<string, double> ReservedShares { get; set; } = PipelineCatalog.Steps
        .Where(step => step.ReservedRiotShare is not null)
        .ToDictionary(step => step.Name, step => step.ReservedRiotShare!.Value, StringComparer.Ordinal);

    /// <summary>
    /// How long after its last request a reserved caller still counts as active, in seconds. Covers the
    /// database work between two calls of the same run, so a permanent worker cannot take the reservation back
    /// in between.
    /// </summary>
    [Range(0, 600)]
    public int ReservationLingerSeconds { get; set; } = 5;
}
