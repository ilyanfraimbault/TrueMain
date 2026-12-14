using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;
using TrueMain.RateLimiting;

namespace TrueMain.Options;

/// <summary>
/// Public-API throttling, bound from <c>RateLimit:*</c>. Configuration rather than constants
/// because a traffic spike is exactly when a code change is the slowest lever: prod only rolls on
/// a published release.
/// </summary>
/// <remarks>
/// <para>
/// The partition key is the visitor's IP, not the connection's. Browsers never reach this API:
/// the public site and the admin portal proxy every request through their servers, so
/// partitioning on the connection address would collapse every visitor into one site-wide bucket.
/// </para>
/// <para>
/// <see cref="ClientIpHeader"/> is read last entry first, and that direction is its whole
/// security. Caddy appends the peer it observed to any <c>X-Forwarded-For</c> the client sent, so
/// only the last entry is written by our own edge; the earlier ones are attacker-controlled and
/// would hand any caller an unlimited supply of fresh buckets.
/// </para>
/// </remarks>
public sealed class RateLimitOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "RateLimit";

    static string IApiOptions.Section => SectionName;

    /// <summary>
    /// Requests allowed per <see cref="WindowSeconds"/>, per visitor. Sized for a real reader: a page
    /// fans out into a handful of reads, so a person browsing quickly stays well under it while a
    /// scraper does not.
    /// </summary>
    public int PermitLimit { get; set; } = 500;

    /// <summary>Length of the fixed window, in seconds.</summary>
    public int WindowSeconds { get; set; } = 60;

    /// <summary>
    /// Requests held rather than rejected once a visitor's window is spent. Kept small: a queued
    /// request holds a connection while it waits, so a deep queue turns a burst of clean 429s into
    /// 502s and 504s further up the chain.
    /// </summary>
    public int QueueLimit { get; set; } = 10;

    /// <summary>
    /// Networks, in CIDR notation, whose connections may speak for another address through
    /// <see cref="ClientIpHeader"/>. Defaults to the private ranges, where both frontend proxies sit;
    /// anything else is keyed on the address it connected from, so the header cannot be used to escape
    /// the limit. Empty disables the lookup.
    /// </summary>
    public string[] TrustedProxies { get; set; } =
        ["127.0.0.0/8", "::1/128", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7"];

    /// <summary>
    /// Header carrying the forwarded client address. Empty falls back to the connection address,
    /// which is only right when nothing sits in front of the API.
    /// </summary>
    public string ClientIpHeader { get; set; } = "X-Forwarded-For";

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (PermitLimit <= 0)
        {
            yield return new ValidationResult("RateLimit:PermitLimit must be greater than 0.");
        }

        if (WindowSeconds <= 0)
        {
            yield return new ValidationResult("RateLimit:WindowSeconds must be greater than 0.");
        }

        if (QueueLimit < 0)
        {
            yield return new ValidationResult("RateLimit:QueueLimit must be >= 0.");
        }

        if (!TrustedProxies.All(ClientAddressResolver.IsParsableNetwork))
        {
            yield return new ValidationResult("RateLimit:TrustedProxies must be CIDR ranges, e.g. \"172.16.0.0/12\". A typo here would "
                + "silently stop the limiter from reading the forwarded address and collapse every visitor "
                + "back onto the proxy's own partition.");
        }
    }
}
