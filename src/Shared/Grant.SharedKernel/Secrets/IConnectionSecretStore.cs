using Grant.SharedKernel.Networking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Grant.SharedKernel.Secrets;

/// <summary>
/// Reads Grant's privileged credentials for database servers, by secret name. A secret names the
/// servers it may be used against, and a store gives its credential for those servers only:
/// whatever asks for it (the connection check, M04's accounts, M10's secret managers), Grant sends
/// a credential to no other server.
/// </summary>
public interface IConnectionSecretStore
{
    /// <summary>
    /// The credential the secret holds, for that server; without reading the credential when the
    /// secret does not name the server.
    /// </summary>
    ValueTask<SecretLookup> FindAsync(SecretName name, ServerEndpoint server, CancellationToken cancellationToken);
}

/// <summary>What looking a secret up for a server found.</summary>
public union SecretLookup(ConnectionCredential, SecretMissing, SecretNotAllowed);

/// <summary>No secret has that name, or it lacks its username or password.</summary>
public sealed record SecretMissing;

/// <summary>The secret names no server, or not this one: its credential was not read.</summary>
public sealed record SecretNotAllowed;

/// <summary>
/// Credentials from configuration, until secret managers arrive (M10): section
/// <c>ConnectionSecrets:&lt;name&gt;</c> with <c>Hosts</c>, <c>Username</c>, <c>Password</c> and,
/// optionally, <c>TrustServerCertificate</c>. <c>Hosts</c> lists the servers the secret may be used
/// against (<see cref="AllowedServer.TryParse"/>), as indexed entries (<c>Hosts:0</c>,
/// <c>Hosts:1</c>) or one comma-separated value; a secret that names none is used nowhere. Set them
/// as environment variables (<c>ConnectionSecrets__sales-production__Password</c>) from the
/// platform's secret store, or as user secrets locally; never in <c>appsettings.json</c>. Read at
/// each call, so a rotated secret takes effect without a restart when the configuration reloads.
/// </summary>
public sealed partial class ConfigurationConnectionSecretStore(
    IConfiguration configuration,
    ILogger<ConfigurationConnectionSecretStore> logger) : IConnectionSecretStore
{
    /// <summary>The configuration section that holds the secrets.</summary>
    public const string Section = "ConnectionSecrets";

    /// <inheritdoc />
    public ValueTask<SecretLookup> FindAsync(SecretName name, ServerEndpoint server, CancellationToken cancellationToken)
        => ValueTask.FromResult(Find(name, server));

    private SecretLookup Find(SecretName name, ServerEndpoint server)
    {
        var secret = configuration.GetSection(Section).GetSection(name.Value);
        if (!secret.Exists())
        {
            return new SecretMissing();
        }

        // The servers first: the credential is not even read for a server the secret does not name.
        if (!AllowedServers(name, secret).Any(allowed => allowed.Allows(server)))
        {
            LogServerNotAllowed(logger, name, server);
            return new SecretNotAllowed();
        }

        var username = secret["Username"];
        var password = secret["Password"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return new SecretMissing();
        }

        var trust = bool.TryParse(secret["TrustServerCertificate"], out var parsed) && parsed;
        return new ConnectionCredential(username, password, trust);
    }

    private IEnumerable<AllowedServer> AllowedServers(SecretName name, IConfigurationSection secret)
    {
        var hosts = secret.GetSection("Hosts");
        IEnumerable<string?> entries = hosts.Value is { } list
            ? list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : hosts.GetChildren().Select(entry => entry.Value);
        foreach (var entry in entries)
        {
            if (AllowedServer.TryParse(entry, out var allowed))
            {
                yield return allowed;
            }
            else
            {
                LogInvalidHost(logger, name, entry);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Secret {SecretName} does not name server {Server}: its credential was not read.")]
    private static partial void LogServerNotAllowed(ILogger logger, SecretName secretName, ServerEndpoint server);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Secret {SecretName} has a Hosts entry that is not a host or host:port, ignored: {Entry}.")]
    private static partial void LogInvalidHost(ILogger logger, SecretName secretName, string? entry);
}
