using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Grant.SharedKernel.Networking;

namespace Grant.SharedKernel.Secrets;

/// <summary>
/// A server a secret may be used against, as one of the secret's <c>Hosts</c> entries names it:
/// a host, on any port, or a host and a port. The host is compared with the database's host as
/// registered, case aside: no name is resolved and no wildcard is expanded.
/// </summary>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">Its port, or <see langword="null"/> for any port.</param>
public sealed record AllowedServer(HostName Host, PortNumber? Port)
{
    /// <summary>Whether this entry names the server.</summary>
    public bool Allows(ServerEndpoint server) => Host == server.Host && (Port is not { } port || port == server.Port);

    /// <summary>
    /// Reads an entry: <c>db.example.com</c> or <c>10.0.0.12</c> (any port),
    /// <c>db.example.com:5432</c>, an IPv6 address in brackets (<c>[fd00::12]</c>, any port) or an
    /// IPv6 address in brackets and a port (<c>[fd00::12]:5432</c>). An IPv6 address without
    /// brackets is refused: <c>fd00::12:5432</c> would read as another address.
    /// </summary>
    public static bool TryParse(string? entry, [NotNullWhen(true)] out AllowedServer? server)
    {
        server = null;
        if (string.IsNullOrWhiteSpace(entry))
        {
            return false;
        }

        var text = entry.AsSpan().Trim();
        ReadOnlySpan<char> host;
        ReadOnlySpan<char> port = default;
        var hasPort = false;
        var colons = text.Count(':');
        if (text.StartsWith('['))
        {
            var close = text.IndexOf(']');
            if (close < 0)
            {
                return false;
            }

            host = text[1..close];
            var rest = text[(close + 1)..];
            if (!rest.IsEmpty)
            {
                if (rest[0] != ':')
                {
                    return false;
                }

                port = rest[1..];
                hasPort = true;
            }
        }
        else if (colons > 1)
        {
            // An IPv6 address without brackets: its last group would read as a port, or not.
            return false;
        }
        else if (colons == 1)
        {
            var colon = text.IndexOf(':');
            host = text[..colon];
            port = text[(colon + 1)..];
            hasPort = true;
        }
        else
        {
            // A name or an IPv4 address.
            host = text;
        }

        if (!HostName.TryCreate(host.ToString(), out var hostName))
        {
            return false;
        }

        if (!hasPort)
        {
            server = new AllowedServer(hostName, null);
            return true;
        }

        if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || !PortNumber.TryCreate(number, out var portNumber))
        {
            return false;
        }

        server = new AllowedServer(hostName, portNumber);
        return true;
    }
}
