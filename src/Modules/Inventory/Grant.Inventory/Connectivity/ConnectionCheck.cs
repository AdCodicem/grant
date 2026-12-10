using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;

namespace Grant.Inventory.Connectivity;

/// <summary>What a check found, and the server's version when it answered.</summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="ServerVersion">The engine's version, when Grant signed in.</param>
public sealed record ConnectionProbe(ConnectionCheckOutcome Outcome, string? ServerVersion);

/// <summary>The server, catalog and credential a check uses.</summary>
/// <param name="DatabaseId">The database checked, for the logs.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="Credential">Grant's credential for the server.</param>
public sealed record ConnectionTarget(DatabaseId DatabaseId, HostName Host, PortNumber Port, CatalogName Catalog, ConnectionCredential Credential);

/// <summary>Checks Grant's connection to the servers of one engine.</summary>
public interface IConnectionChecker
{
    /// <summary>The engine this checker speaks to.</summary>
    DatabaseEngine Engine { get; }

    /// <summary>Connects, signs in, opens the catalog and reads the server's version; never throws for a server-side failure.</summary>
    Task<ConnectionProbe> CheckAsync(ConnectionTarget target, CancellationToken cancellationToken);
}

/// <summary>How long a check waits for the server.</summary>
internal static class ConnectionCheckLimits
{
    public const int TimeoutSeconds = 10;
}
