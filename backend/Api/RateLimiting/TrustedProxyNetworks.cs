using System.Net;
using Microsoft.Extensions.Options;
using TrueMain.Options;

namespace TrueMain.RateLimiting;

/// <summary>
/// The parsed <c>RateLimit:TrustedProxies</c> ranges, resolved once rather than in the partition
/// factory, which runs on every request.
/// </summary>
public sealed class TrustedProxyNetworks
{
    public TrustedProxyNetworks(IOptions<RateLimitOptions> options)
        => Networks = ClientAddressResolver.ParseNetworks(options.Value.TrustedProxies);

    /// <summary>Networks allowed to speak for another address.</summary>
    public IReadOnlyList<IPNetwork> Networks { get; }
}
