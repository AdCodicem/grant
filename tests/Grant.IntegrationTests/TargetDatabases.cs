using Testcontainers.MsSql;
using Testcontainers.PostgreSql;

namespace Grant.IntegrationTests;

/// <summary>
/// Servers for Grant to govern, in containers: a PostgreSQL with a <c>sales</c> catalog and a SQL
/// Server with an <c>hr</c> catalog, each with the account Grant checks its connection with.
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
