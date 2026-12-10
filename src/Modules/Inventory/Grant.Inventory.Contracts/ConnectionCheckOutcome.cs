using System.Text.Json.Serialization;

namespace Grant.Inventory.Contracts;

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

    /// <summary>
    /// The call was cancelled while the check ran, once it may have used the credential. Only the
    /// audit trail holds it: the call that was cancelled answers nothing.
    /// </summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled = 10,
}
