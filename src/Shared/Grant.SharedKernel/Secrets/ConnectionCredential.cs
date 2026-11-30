namespace Grant.SharedKernel.Secrets;

/// <summary>
/// Grant's privileged credential for a database server, read from a secret when it is needed and
/// never stored, returned or logged. <see cref="ToString"/> never shows the password.
/// </summary>
public sealed class ConnectionCredential
{
    /// <summary>A credential.</summary>
    /// <param name="username">The account Grant signs in with.</param>
    /// <param name="password">Its password.</param>
    /// <param name="trustServerCertificate">
    /// Whether to accept a server certificate that is not validated (a development server with a
    /// self-signed certificate); on PostgreSQL it also allows a connection without TLS.
    /// </param>
    public ConnectionCredential(string username, string password, bool trustServerCertificate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrEmpty(password);
        Username = username;
        Password = password;
        TrustServerCertificate = trustServerCertificate;
    }

    /// <summary>The account Grant signs in with.</summary>
    public string Username { get; }

    /// <summary>Its password.</summary>
    public string Password { get; }

    /// <summary>Whether a server certificate that is not validated is accepted.</summary>
    public bool TrustServerCertificate { get; }

    /// <inheritdoc />
    public override string ToString() => $"{Username} (password hidden)";
}
