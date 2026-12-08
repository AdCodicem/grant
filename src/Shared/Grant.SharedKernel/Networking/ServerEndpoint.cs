using System.Globalization;

namespace Grant.SharedKernel.Networking;

/// <summary>A database server as Grant reaches it: a host and a port.</summary>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The port it listens on.</param>
public sealed record ServerEndpoint(HostName Host, PortNumber Port)
{
    /// <summary><c>host:port</c>, with an IPv6 address in brackets (<c>[fd00::1]:5432</c>).</summary>
    public override string ToString() => Host.Value.Contains(':', StringComparison.Ordinal)
        ? string.Create(CultureInfo.InvariantCulture, $"[{Host.Value}]:{Port.Value}")
        : string.Create(CultureInfo.InvariantCulture, $"{Host.Value}:{Port.Value}");
}
