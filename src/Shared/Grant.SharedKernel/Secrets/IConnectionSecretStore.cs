using Microsoft.Extensions.Configuration;

namespace Grant.SharedKernel.Secrets;

/// <summary>Reads Grant's privileged credentials for database servers, by secret name.</summary>
public interface IConnectionSecretStore
{
    /// <summary>The credential the secret holds, or <see langword="null"/> when no such secret exists.</summary>
    ValueTask<ConnectionCredential?> FindAsync(SecretName name, CancellationToken cancellationToken);
}

/// <summary>
/// Credentials from configuration, until secret managers arrive (M10): section
/// <c>ConnectionSecrets:&lt;name&gt;</c> with <c>Username</c>, <c>Password</c> and, optionally,
/// <c>TrustServerCertificate</c>. Set them as environment variables
/// (<c>ConnectionSecrets__sales-production__Password</c>) from the platform's secret store, or as
/// user secrets locally; never in <c>appsettings.json</c>. Read at each call, so a rotated
/// secret takes effect without a restart when the configuration reloads.
/// </summary>
public sealed class ConfigurationConnectionSecretStore(IConfiguration configuration) : IConnectionSecretStore
{
    /// <summary>The configuration section that holds the secrets.</summary>
    public const string Section = "ConnectionSecrets";

    /// <inheritdoc />
    public ValueTask<ConnectionCredential?> FindAsync(SecretName name, CancellationToken cancellationToken)
    {
        var secret = configuration.GetSection(Section).GetSection(name.Value);
        var username = secret["Username"];
        var password = secret["Password"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return ValueTask.FromResult<ConnectionCredential?>(null);
        }

        var trust = bool.TryParse(secret["TrustServerCertificate"], out var parsed) && parsed;
        return ValueTask.FromResult<ConnectionCredential?>(new ConnectionCredential(username, password, trust));
    }
}
