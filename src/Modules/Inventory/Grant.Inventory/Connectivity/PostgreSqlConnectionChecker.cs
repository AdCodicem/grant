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
            // Validate the server's certificate unless the secret says this server cannot be.
            SslMode = target.Credential.TrustServerCertificate ? SslMode.Prefer : SslMode.VerifyFull,
            Timeout = ConnectionCheckLimits.TimeoutSeconds,
            CommandTimeout = ConnectionCheckLimits.TimeoutSeconds,
            // A check opens one connection: no pool keeps the credential alive afterwards.
            Pooling = false,
            ApplicationName = "Grant connection check",
        };

        try
        {
            await using var connection = new NpgsqlConnection(builder.ConnectionString);
            await connection.OpenAsync(cancellationToken);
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
        catch (Exception exception) when (Classify(exception) is { } outcome && !cancellationToken.IsCancellationRequested)
        {
            LogCheckFailed(logger, exception, target.DatabaseId, outcome);
            return new ConnectionProbe(outcome, null);
        }
    }

    private static ConnectionCheckOutcome? Classify(Exception exception) => exception switch
    {
        PostgresException { SqlState: PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification }
            => ConnectionCheckOutcome.AuthenticationFailed,
        PostgresException { SqlState: PostgresErrorCodes.InvalidCatalogName or PostgresErrorCodes.InsufficientPrivilege }
            => ConnectionCheckOutcome.CatalogUnavailable,
        NpgsqlException { InnerException: SocketException or TimeoutException or IOException or System.Security.Authentication.AuthenticationException }
            => ConnectionCheckOutcome.Unreachable,
        NpgsqlException { IsTransient: true } => ConnectionCheckOutcome.Unreachable,
        SocketException or TimeoutException => ConnectionCheckOutcome.Unreachable,
        NpgsqlException or InvalidOperationException or FormatException => ConnectionCheckOutcome.Failed,
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "The connection check of database {DatabaseId} failed: {Outcome}.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception, DatabaseId databaseId, ConnectionCheckOutcome outcome);
}
