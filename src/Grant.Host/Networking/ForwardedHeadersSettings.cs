using System.Net;

namespace Grant.Host.Networking;

/// <summary>
/// The reverse proxies whose <c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c> headers are
/// trusted (section <c>ForwardedHeaders</c>). Empty by default: no proxy is trusted, and the
/// headers are ignored whoever sends them.
/// </summary>
internal sealed class ForwardedHeadersSettings
{
    public const string Section = "ForwardedHeaders";

    /// <summary>The addresses of the trusted proxies, such as <c>10.0.0.10</c> or <c>fd00::10</c>.</summary>
    public IList<string> KnownProxies { get; } = [];

    /// <summary>The networks of the trusted proxies, in CIDR notation, such as <c>10.0.0.0/8</c>.</summary>
    public IList<string> KnownNetworks { get; } = [];

    /// <summary>Whether a proxy or network is configured: otherwise the headers are ignored.</summary>
    public bool IsEnabled => KnownProxies.Count > 0 || KnownNetworks.Count > 0;

    /// <summary>The configured proxies, every one a valid address.</summary>
    public IEnumerable<IPAddress> Proxies => KnownProxies.Select(value => IPAddress.TryParse(value, out var address) ? address : null).OfType<IPAddress>();

    /// <summary>The configured networks, every one a valid CIDR block.</summary>
    public IEnumerable<IPNetwork> Networks => KnownNetworks.Select(value => TryParseNetwork(value, out var network) ? network : (IPNetwork?)null).OfType<IPNetwork>();

    /// <summary>
    /// Whether every value parses: an address for a proxy, a network address with its prefix
    /// length (no host bits set) for a network.
    /// </summary>
    public bool IsValid =>
        KnownProxies.All(value => IPAddress.TryParse(value, out _))
        && KnownNetworks.All(value => TryParseNetwork(value, out _));

    /// <summary>
    /// Parses a CIDR block, refusing one whose address has host bits set (<c>10.0.0.1/8</c>), which
    /// would otherwise widen silently to its network.
    /// </summary>
    private static bool TryParseNetwork(string value, out IPNetwork network)
    {
        network = default;
        var slash = value.IndexOf('/', StringComparison.Ordinal);
        return slash > 0
            && IPAddress.TryParse(value.AsSpan(0, slash), out var address)
            && IPNetwork.TryParse(value, out network)
            && network.BaseAddress.Equals(address);
    }
}
