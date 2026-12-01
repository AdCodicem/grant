using System.Globalization;
using Grant.Inventory.Contracts;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Grant.Inventory.Connectivity;

/// <summary>
/// Checks Grant's connection to a SQL Server: SQL Server 2017 (version 14) and later, Azure SQL
/// Database and Azure SQL Managed Instance.
/// </summary>
public sealed partial class SqlServerConnectionChecker(ILogger<SqlServerConnectionChecker> logger) : IConnectionChecker
{
    /// <summary>SQL Server 2017, the oldest version still in Microsoft's support.</summary>
    public const int MinimumMajorVersion = 14;

    // SERVERPROPERTY('EngineEdition'): Azure SQL Database and Managed Instance report a fixed
    // version (12) but always run the current engine.
    private const int AzureSqlDatabase = 5;
    private const int AzureSqlManagedInstance = 8;

    // SqlException.Number values that mean no server answered or TLS failed.
    private static readonly HashSet<int> NetworkErrors = [-2, 2, 20, 35, 40, 53, 121, 258, 1225, 10053, 10054, 10060, 10061, 11001, 11004];

    /// <inheritdoc />
    public DatabaseEngine Engine => DatabaseEngine.SqlServer;

    /// <inheritdoc />
    public async Task<ConnectionProbe> CheckAsync(ConnectionTarget target, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = string.Create(CultureInfo.InvariantCulture, $"tcp:{target.Host.Value},{target.Port.Value}"),
            InitialCatalog = target.Catalog.Value,
            UserID = target.Credential.Username,
            Password = target.Credential.Password,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = target.Credential.TrustServerCertificate,
            ConnectTimeout = ConnectionCheckLimits.TimeoutSeconds,
            CommandTimeout = ConnectionCheckLimits.TimeoutSeconds,
            ConnectRetryCount = 0,
            // Tries every address the host resolves to in parallel: without it, a name with an
            // IPv6 and an IPv4 address (localhost) waits out the timeout on the first one.
            MultiSubnetFailover = true,
            // A check opens one connection: no pool keeps the credential alive afterwards.
            Pooling = false,
            ApplicationName = "Grant connection check",
        };

        try
        {
            await using var connection = new SqlConnection(builder.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(
                "SELECT CAST(SERVERPROPERTY('ProductMajorVersion') AS int), CAST(SERVERPROPERTY('EngineEdition') AS int), CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128))",
                connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            var major = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
            var edition = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
            var version = reader.IsDBNull(2) ? null : reader.GetString(2);

            var supported = edition is AzureSqlDatabase or AzureSqlManagedInstance || major >= MinimumMajorVersion;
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
        // 18456: login failed; 18487 and 18488: password expired or must change.
        SqlException { Number: 18456 or 18487 or 18488 } => ConnectionCheckOutcome.AuthenticationFailed,
        // 4060: cannot open the database requested by the login.
        SqlException { Number: 4060 } => ConnectionCheckOutcome.CatalogUnavailable,
        SqlException sql when NetworkErrors.Contains(sql.Number) => ConnectionCheckOutcome.Unreachable,
        SqlException { InnerException: System.ComponentModel.Win32Exception or System.Net.Sockets.SocketException or System.Security.Authentication.AuthenticationException }
            => ConnectionCheckOutcome.Unreachable,
        SqlException or InvalidOperationException => ConnectionCheckOutcome.Failed,
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "The connection check of database {DatabaseId} failed: {Outcome}.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception, DatabaseId databaseId, ConnectionCheckOutcome outcome);
}
