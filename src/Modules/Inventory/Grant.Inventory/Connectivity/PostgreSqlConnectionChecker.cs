using System.Globalization;
using System.Net.Sockets;
using Grant.Inventory.Contracts;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Grant.Inventory.Connectivity;

/// <summary>Checks Grant's connection to a PostgreSQL server; versions 15 and later are supported.</summary>
public sealed partial class PostgreSqlConnectionChecker(ILogger<PostgreSqlConnectionChecker> logger) : IConnectionChecker
{
    /// <summary>The oldest major version still supported by the PostgreSQL community (14 ended in November 2026).</summary>
    public const int MinimumMajorVersion = 15;

    /// <inheritdoc />
    public DatabaseEngine Engine => DatabaseEngine.PostgreSql;

    /// <inheritdoc />
    public async Task<ConnectionProbe> CheckAsync(ConnectionTarget target, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = target.Host.Value,
            Port = target.Port.Value,
            Database = target.Catalog.Value,
            Username = target.Credential.Username,
            Password = target.Credential.Password,
            // Always encrypted, as on SQL Server; the certificate is validated unless the secret says
            // this server's cannot be.
            SslMode = target.Credential.TrustServerCertificate ? SslMode.Require : SslMode.VerifyFull,
            // GSS encryption would replace TLS when the host holds Kerberos credentials, and its
            // default (Prefer) retries every failed attempt, signing in twice with a wrong password.
            GssEncryptionMode = GssEncryptionMode.Disable,
            // SCRAM only: no server, Grant's or an impostor, gets the password itself (cleartext or
            // MD5). Channel binding, where the server offers it, ties the exchange to the TLS session.
            RequireAuth = "ScramSHA256",
            ChannelBinding = ChannelBinding.Prefer,
            Timeout = ConnectionCheckLimits.TimeoutSeconds,
            CommandTimeout = ConnectionCheckLimits.TimeoutSeconds,
            // A check opens one connection: no pool keeps the credential alive afterwards.
            Pooling = false,
            ApplicationName = "Grant connection check",
        };

        // Npgsql reports a server that refuses TLS and a server that asks for a refused
        // authentication alike; whether the TLS handshake began tells them apart.
        var tlsStarted = false;
        var opened = false;
        try
        {
            await using var connection = new NpgsqlConnection(builder.ConnectionString);
            connection.SslClientAuthenticationOptionsCallback = _ => tlsStarted = true;
            await connection.OpenAsync(cancellationToken);
            opened = true;
            await using var command = new NpgsqlCommand("SELECT current_setting('server_version_num'), current_setting('server_version'), version()", connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            var versionNumber = int.Parse(reader.GetString(0), CultureInfo.InvariantCulture);
            var version = reader.GetString(1);
            var description = reader.GetString(2);

            // Forks that speak the protocol (Redshift, CockroachDB) describe themselves otherwise.
            var supported = description.StartsWith("PostgreSQL ", StringComparison.Ordinal)
                && versionNumber / 10000 >= MinimumMajorVersion;
            return new ConnectionProbe(supported ? ConnectionCheckOutcome.Succeeded : ConnectionCheckOutcome.UnsupportedServer, version);
        }
        catch (Exception exception) when (Classify(exception, tlsStarted, opened) is { } outcome && !cancellationToken.IsCancellationRequested)
        {
            LogCheckFailed(logger, exception, target.DatabaseId, outcome);
            return new ConnectionProbe(outcome, null);
        }
    }

    private static ConnectionCheckOutcome? Classify(Exception exception, bool tlsStarted, bool opened) => exception switch
    {
        PostgresException { SqlState: PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification }
            => ConnectionCheckOutcome.AuthenticationFailed,
        PostgresException { SqlState: PostgresErrorCodes.InvalidCatalogName or PostgresErrorCodes.InsufficientPrivilege }
            => ConnectionCheckOutcome.CatalogUnavailable,
        NpgsqlException { InnerException: SocketException or TimeoutException or IOException or System.Security.Authentication.AuthenticationException }
            => ConnectionCheckOutcome.Unreachable,
        NpgsqlException { IsTransient: true } => ConnectionCheckOutcome.Unreachable,
        // Npgsql itself ended the handshake: before TLS, the server refused it; after, the server
        // asked for an authentication other than SCRAM, or broke the protocol.
        NpgsqlException { InnerException: null } and not PostgresException when !opened
            => tlsStarted ? ConnectionCheckOutcome.UnsupportedServer : ConnectionCheckOutcome.Unreachable,
        // What Npgsql raises for a server that answers what it cannot follow: an authentication
        // request it does not know, or SCRAM parameters it refuses.
        NotSupportedException or ArgumentException when !opened
            => tlsStarted ? ConnectionCheckOutcome.UnsupportedServer : ConnectionCheckOutcome.Unreachable,
        SocketException or TimeoutException or IOException or System.Security.Authentication.AuthenticationException
            => ConnectionCheckOutcome.Unreachable,
        NpgsqlException or InvalidOperationException or FormatException => ConnectionCheckOutcome.Failed,
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "The connection check of database {DatabaseId} failed: {Outcome}.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception, DatabaseId databaseId, ConnectionCheckOutcome outcome);
}
