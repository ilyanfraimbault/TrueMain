using System.Net;
using System.Net.Sockets;

namespace TrueMain.RateLimiting;

/// <summary>
/// Resolves the address a rate-limit partition is keyed on. Its own type because the rule is a
/// security boundary (see <see cref="Resolve"/>) and an inline lambda cannot be tested.
/// </summary>
public static class ClientAddressResolver
{
    /// <summary>
    /// The visitor's address: the last entry of <paramref name="headerName"/> when the request reached
    /// us through a trusted proxy, and the connection address otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two independent conditions guard the header, because a forwarded address is a claim and the
    /// limiter's value is that a caller cannot choose their own partition.
    /// </para>
    /// <para>
    /// First, the connection must come from a trusted proxy (<paramref name="trustedProxies"/>). The
    /// API container publishes its port on the host, so "only reachable through Caddy" is a firewall
    /// property, not an application one: a caller reaching the port directly is keyed on the address
    /// it connected from.
    /// </para>
    /// <para>
    /// Second, the last entry wins. Our edge appends the peer it observed to whatever the caller sent,
    /// so every entry but the final one is attacker-controlled, and keying on one would hand a client
    /// an unlimited supply of fresh partitions.
    /// </para>
    /// </remarks>
    public static string Resolve(
        HttpContext context,
        string headerName,
        IReadOnlyList<IPNetwork> trustedProxies)
    {
        var connection = context.Connection.RemoteIpAddress;

        if (!string.IsNullOrWhiteSpace(headerName)
            && IsTrustedProxy(connection, trustedProxies)
            && context.Request.Headers.TryGetValue(headerName, out var forwarded))
        {
            for (var line = forwarded.Count - 1; line >= 0; line--)
            {
                var hops = forwarded[line];
                if (string.IsNullOrWhiteSpace(hops))
                {
                    continue;
                }

                var lastHop = hops.AsSpan()[(hops.LastIndexOf(',') + 1)..].Trim();
                if (!lastHop.IsEmpty)
                {
                    return lastHop.ToString();
                }
            }
        }

        return connection?.ToString() ?? "unknown";
    }

    /// <summary>
    /// Parses CIDR notation (<c>172.16.0.0/12</c>) into the networks <see cref="Resolve"/> accepts a
    /// forwarded address from. Unparsable entries are dropped, not thrown on: startup validation
    /// rejects them, and falling back to the connection address is the safe direction.
    /// </summary>
    public static IReadOnlyList<IPNetwork> ParseNetworks(IEnumerable<string> cidrs)
    {
        var networks = new List<IPNetwork>();
        foreach (var cidr in cidrs)
        {
            if (TryParseNetwork(cidr, out var network))
            {
                networks.Add(network);
            }
        }

        return networks;
    }

    /// <summary>
    /// Whether <paramref name="cidr"/> is well-formed CIDR notation, so a typo in
    /// <c>RateLimit:TrustedProxies</c> fails the boot instead of silently disabling the lookup.
    /// </summary>
    public static bool IsParsableNetwork(string cidr) => TryParseNetwork(cidr, out _);

    private static bool TryParseNetwork(string cidr, out IPNetwork network)
    {
        network = default;
        var separator = cidr.LastIndexOf('/');
        if (separator < 0
            || !IPAddress.TryParse(cidr.AsSpan()[..separator], out var prefix)
            || !int.TryParse(cidr.AsSpan()[(separator + 1)..], out var prefixLength))
        {
            return false;
        }

        var maximumLength = prefix.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
        if (prefixLength < 0 || prefixLength > maximumLength)
        {
            return false;
        }

        network = new IPNetwork(prefix, prefixLength);
        return true;
    }

    private static bool IsTrustedProxy(IPAddress? connection, IReadOnlyList<IPNetwork> trustedProxies)
    {
        if (connection is null)
        {
            return false;
        }

        // An IPv4 peer on a dual-stack socket arrives as ::ffff:a.b.c.d, which no IPv4 network
        // contains; unmap it first.
        var candidate = connection.IsIPv4MappedToIPv6 ? connection.MapToIPv4() : connection;

        for (var network = 0; network < trustedProxies.Count; network++)
        {
            if (trustedProxies[network].Contains(candidate))
            {
                return true;
            }
        }

        return false;
    }
}
