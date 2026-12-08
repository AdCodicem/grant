using System.Text.Json.Serialization;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;

namespace Grant.Inventory.Connectivity;

/// <summary>
/// What a connection check found, in words an administrator acts on. The server's own error
/// never reaches the browser: it may name accounts, hosts or internal details; it goes to the
/// logs only.
/// </summary>
public enum ConnectionCheckOutcome
{
    /// <summary>Grant reached the server, signed in, opened the catalog and found a supported engine and version.</summary>
    [JsonStringEnumMemberName("succeeded")]
    Succeeded = 1,

    /// <summary>The database names no secret: Grant has no credential for it.</summary>
    [JsonStringEnumMemberName("secret-not-configured")]
    SecretNotConfigured = 2,

    /// <summary>The database names a secret that Grant's configuration does not hold.</summary>
    [JsonStringEnumMemberName("secret-missing")]
    SecretMissing = 3,

    /// <summary>
    /// The secret does not name the database's host and port among the servers it may be used
    /// against: Grant did not read the credential, and sent it nowhere.
    /// </summary>
    [JsonStringEnumMemberName("secret-not-allowed")]
    SecretNotAllowed = 9,

    /// <summary>
    /// No server answered at the host and port, in time, or TLS failed: the server refused it, or
    /// its certificate could not be validated.
    /// </summary>
    [JsonStringEnumMemberName("unreachable")]
    Unreachable = 4,

    /// <summary>The server refused the credential.</summary>
    [JsonStringEnumMemberName("authentication-failed")]
    AuthenticationFailed = 5,

    /// <summary>Signed in, but the catalog does not exist or the account may not open it.</summary>
    [JsonStringEnumMemberName("catalog-unavailable")]
    CatalogUnavailable = 6,

    /// <summary>
    /// The server runs another engine or a version Grant does not support, or, on PostgreSQL,
    /// asked Grant to sign in otherwise than with SCRAM.
    /// </summary>
    [JsonStringEnumMemberName("unsupported-server")]
    UnsupportedServer = 7,

    /// <summary>Any other failure; the logs say more.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed = 8,
}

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
