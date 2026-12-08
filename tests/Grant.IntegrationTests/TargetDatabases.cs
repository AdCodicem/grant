using Testcontainers.MsSql;
using Testcontainers.PostgreSql;

namespace Grant.IntegrationTests;

/// <summary>
/// Servers for Grant to govern, in containers: a PostgreSQL with a <c>sales</c> catalog and a SQL
/// Server with an <c>hr</c> catalog, each with the account Grant checks its connection with. Both
/// serve TLS with a self-signed certificate, as Grant requires: PostgreSQL with the image's
/// snake-oil certificate, SQL Server with the one it generates.
/// </summary>
public sealed class TargetDatabases : IAsyncLifetime
{
    public const string PostgreSqlCatalog = "sales";
    public const string SqlServerCatalog = "hr";

    private PostgreSqlContainer? _postgres;
    private MsSqlContainer? _sqlServer;

    public bool IsAvailable { get; private set; }

    public string PostgreSqlHost => _postgres!.Hostname;

    public int PostgreSqlPort => _postgres!.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort);

    public string SqlServerHost => _sqlServer!.Hostname;

    public int SqlServerPort => _sqlServer!.GetMappedPublicPort(MsSqlBuilder.MsSqlPort);

    /// <summary>The PostgreSQL server as a secret's <c>Hosts</c> entry names it.</summary>
    public string PostgreSqlEndpoint => $"{PostgreSqlHost}:{PostgreSqlPort}";

    /// <summary>The SQL Server as a secret's <c>Hosts</c> entry names it.</summary>
    public string SqlServerEndpoint => $"{SqlServerHost}:{SqlServerPort}";

    public static string PostgreSqlUsername => "grant_check";

    public static string SqlServerUsername => "sa";

    // Generated for each run: no credential, even a throwaway one, lives in the repository.
    // Upper and lower case, digits and a symbol meet SQL Server's password policy.
    public string PostgreSqlPassword { get; } = $"Pg-{Guid.NewGuid():N}";

    public string SqlServerPassword { get; } = $"Sql-{Guid.NewGuid():N}-X";

    public async ValueTask InitializeAsync()
    {
        try
        {
            _postgres = new PostgreSqlBuilder("postgres:18.7")
                .WithDatabase(PostgreSqlCatalog)
                .WithUsername(PostgreSqlUsername)
                .WithPassword(PostgreSqlPassword)
                .WithCommand(
                    "-c", "ssl=on",
                    "-c", "ssl_cert_file=/etc/ssl/certs/ssl-cert-snakeoil.pem",
                    "-c", "ssl_key_file=/etc/ssl/private/ssl-cert-snakeoil.key")
                .Build();
            _sqlServer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04")
                .WithPassword(SqlServerPassword)
                .Build();
            await Task.WhenAll(_postgres.StartAsync(), _sqlServer.StartAsync());
            var created = await _sqlServer.ExecScriptAsync($"CREATE DATABASE {SqlServerCatalog};");
            if (created.ExitCode != 0)
            {
                throw new InvalidOperationException($"Creating the {SqlServerCatalog} database failed: {created.Stderr}");
            }
        }
        catch (Exception) when (!IsCi)
        {
            // No Docker on this developer machine: the tests skip themselves.
            return;
        }

        IsAvailable = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }

        if (_sqlServer is not null)
        {
            await _sqlServer.DisposeAsync();
        }
    }

    private static bool IsCi => Environment.GetEnvironmentVariable("CI") is "true" or "1";
}
