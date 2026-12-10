using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grant.IntegrationTests.Audit;
using Grant.SharedKernel.Auditing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Grant.IntegrationTests.Inventory;

public sealed class ConnectionCheckEndpointsTests(GrantApiFactory api, TargetDatabases targets)
    : IClassFixture<GrantApiFactory>, IClassFixture<TargetDatabases>, IAsyncLifetime
{
    private const string Admin = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        Assert.SkipUnless(targets.IsAvailable, "Docker is not available or the target database containers did not start.");
        await api.ResetAsync();
        using var client = api.CreateClient(Admin, AdminRole);
        await InventoryApi.DefineEnvironmentAsync(client, "production", "production");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task CheckConnection_should_succeed_against_postgresql()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterPostgreSqlAsync(client, "pg-ok");
        Secret("pg-ok", targets.PostgreSqlEndpoint, TargetDatabases.PostgreSqlUsername, targets.PostgreSqlPassword);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("succeeded");
        result.GetProperty("serverVersion").GetString().Should().StartWith("18.");
        result.GetProperty("checkedAt").GetDateTimeOffset().Should().Be(GrantApiFactory.Now);
        var record = await api.SingleAuditRecordAsync("inventory.database.connection-checked");
        record.Category.Should().Be(AuditCategory.Privileged);
        record.Outcome.Should().Be(AuditOutcome.Succeeded);
        record.Actor.Value.Should().Be(Admin);
        AuditApi.TargetsOf(record).Should().Equal($"database:{database[(database.LastIndexOf('/') + 1)..]}");
        var details = AuditApi.DetailsOf(record);
        ((string?)details["result"]).Should().Be("succeeded");
        ((string?)details["serverVersion"]).Should().StartWith("18.");
        ((string?)details["connectionSecret"]).Should().Be("pg-ok");
        record.Details.Should().NotContain(targets.PostgreSqlPassword);
    }

    [Fact]
    public async Task CheckConnection_should_succeed_against_sql_server()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterSqlServerAsync(client, "mssql-ok");
        Secret("mssql-ok", targets.SqlServerEndpoint, TargetDatabases.SqlServerUsername, targets.SqlServerPassword);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("succeeded");
        result.GetProperty("serverVersion").GetString().Should().StartWith("17.");
    }

    [Fact]
    public async Task CheckConnection_should_reach_sql_server_by_a_name_with_several_addresses()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(
            client,
            Payload("sqlserver", "localhost", targets.SqlServerPort, TargetDatabases.SqlServerCatalog, "mssql-localhost"));
        Secret("mssql-localhost", $"localhost:{targets.SqlServerPort}", TargetDatabases.SqlServerUsername, targets.SqlServerPassword);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("succeeded");
    }

    [Fact]
    public async Task CheckConnection_should_report_a_refused_credential_on_postgresql()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterPostgreSqlAsync(client, "pg-wrong");
        Secret("pg-wrong", targets.PostgreSqlEndpoint, TargetDatabases.PostgreSqlUsername, "Wrong-password-1");

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("authentication-failed");
        result.GetProperty("serverVersion").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task CheckConnection_should_report_a_refused_credential_on_sql_server()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterSqlServerAsync(client, "mssql-wrong");
        Secret("mssql-wrong", targets.SqlServerEndpoint, TargetDatabases.SqlServerUsername, "Wrong-password-1");

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("authentication-failed");
    }

    [Fact]
    public async Task CheckConnection_should_report_a_missing_catalog_on_postgresql()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterPostgreSqlAsync(client, "pg-catalog", catalog: "missing");
        Secret("pg-catalog", targets.PostgreSqlEndpoint, TargetDatabases.PostgreSqlUsername, targets.PostgreSqlPassword);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("catalog-unavailable");
    }

    [Fact]
    public async Task CheckConnection_should_report_a_missing_catalog_on_sql_server()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterSqlServerAsync(client, "mssql-catalog", catalog: "missing");
        Secret("mssql-catalog", targets.SqlServerEndpoint, TargetDatabases.SqlServerUsername, targets.SqlServerPassword);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("catalog-unavailable");
    }

    [Fact]
    public async Task CheckConnection_should_report_an_unreachable_server()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, Payload("postgresql", "127.0.0.1", 1, "sales", "nowhere"));
        Secret("nowhere", "127.0.0.1:1", "grant", "Any-password-1");

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("unreachable");
    }

    [Fact]
    public async Task CheckConnection_should_validate_the_certificate_unless_the_secret_trusts_the_server()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterPostgreSqlAsync(client, "pg-tls");
        Secret("pg-tls", targets.PostgreSqlEndpoint, TargetDatabases.PostgreSqlUsername, targets.PostgreSqlPassword, trustServerCertificate: false);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("unreachable");
    }

    [Theory]
    [InlineData("other-host")]
    [InlineData("other-port")]
    [InlineData("no-server")]
    public async Task CheckConnection_should_refuse_a_secret_that_does_not_name_the_server(string binding)
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var secret = $"pg-{binding}";
        var database = await RegisterPostgreSqlAsync(client, secret);
        string? server = binding switch
        {
            "other-host" => $"db.example.com:{targets.PostgreSqlPort}",
            "other-port" => $"{targets.PostgreSqlHost}:{(targets.PostgreSqlPort == 5432 ? 5433 : 5432)}",
            _ => null,
        };
        Secret(secret, server, TargetDatabases.PostgreSqlUsername, targets.PostgreSqlPassword);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("secret-not-allowed");
        result.GetProperty("serverVersion").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task CheckConnection_should_never_send_a_secret_to_a_server_it_does_not_name()
    {
        // The review's attack: an administrator points a database at a server of their own and
        // names the secret of a real one.
        await using var impostor = FakePostgreSqlServer.AskingForPassword(FakePostgreSqlServer.PasswordRequest.Cleartext);
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(
            client,
            Payload("postgresql", "127.0.0.1", impostor.Port, TargetDatabases.PostgreSqlCatalog, "pg-bound"));
        Secret("pg-bound", targets.PostgreSqlEndpoint, TargetDatabases.PostgreSqlUsername, targets.PostgreSqlPassword);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("secret-not-allowed");
        impostor.Connections.Should().Be(0);
    }

    [Fact]
    public async Task CheckConnection_should_send_no_password_to_a_server_that_asks_for_it_in_clear()
    {
        await using var impostor = FakePostgreSqlServer.AskingForPassword(FakePostgreSqlServer.PasswordRequest.Cleartext);
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(
            client,
            Payload("postgresql", "127.0.0.1", impostor.Port, TargetDatabases.PostgreSqlCatalog, "pg-cleartext"));
        var password = $"Never-Sent-{Guid.NewGuid():N}";
        Secret("pg-cleartext", $"127.0.0.1:{impostor.Port}", TargetDatabases.PostgreSqlUsername, password);

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("unsupported-server");
        impostor.StartupReceived.Should().BeTrue();
        impostor.ReceivedPassword.Should().BeNull();
    }

    [Fact]
    public async Task CheckConnection_should_report_a_database_without_a_secret()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(
            client,
            Payload("postgresql", targets.PostgreSqlHost, targets.PostgreSqlPort, TargetDatabases.PostgreSqlCatalog, secret: null));

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("secret-not-configured");
    }

    [Fact]
    public async Task CheckConnection_should_report_a_secret_the_configuration_does_not_hold()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterPostgreSqlAsync(client, "never-configured");

        var result = await CheckAsync(client, database);

        result.GetProperty("outcome").GetString().Should().Be("secret-missing");
    }

    [Fact]
    public async Task CheckConnection_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        var database = await RegisterPostgreSqlAsync(admin, "pg-forbidden");
        using var owner = api.CreateClient("carol");

        var response = await owner.PostAsync($"{database}/connection-check", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CheckConnection_should_return_conflict_when_database_is_retired()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await RegisterPostgreSqlAsync(client, "pg-retired");
        await InventoryApi.RetireAsync(client, database);

        var response = await client.PostAsync($"{database}/connection-check", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CheckConnection_should_return_not_found_when_id_is_unknown()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsync(
            $"{InventoryApi.Databases}/0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f/connection-check",
            content: null,
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CheckConnection_should_never_store_return_or_log_the_credential()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var succeeding = await RegisterPostgreSqlAsync(client, "pg-leak");
        Secret("pg-leak", targets.PostgreSqlEndpoint, TargetDatabases.PostgreSqlUsername, targets.PostgreSqlPassword);
        var failing = await RegisterSqlServerAsync(client, "mssql-leak");
        const string wrongPassword = "Never-Echoed-9d41c";
        Secret("mssql-leak", targets.SqlServerEndpoint, TargetDatabases.SqlServerUsername, wrongPassword);

        var responses = new List<string>();
        foreach (var database in new[] { succeeding, failing })
        {
            using var check = await client.PostAsync($"{database}/connection-check", content: null, TestContext.Current.CancellationToken);
            responses.Add(await check.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            responses.Add(await client.GetStringAsync(database, TestContext.Current.CancellationToken));
        }

        responses.Add(await client.GetStringAsync(InventoryApi.Databases, TestContext.Current.CancellationToken));
        string[] secrets = [targets.PostgreSqlPassword, wrongPassword];
        foreach (var secret in secrets)
        {
            responses.Should().NotContain(response => response.Contains(secret, StringComparison.Ordinal));
            CapturedLogs.Shared.Events.Should().NotContain(log => log.Contains(secret, StringComparison.Ordinal));
            (await DumpInventoryAsync()).Should().NotContain(secret);
        }

        CapturedLogs.Shared.Events.Should().Contain(log => log.Contains("connection check", StringComparison.Ordinal));
    }

    private void Secret(string name, string? server, string username, string password, bool trustServerCertificate = true)
    {
        if (server is not null)
        {
            api.SetSetting($"ConnectionSecrets:{name}:Hosts:0", server);
        }

        api.SetSetting($"ConnectionSecrets:{name}:Username", username);
        api.SetSetting($"ConnectionSecrets:{name}:Password", password);
        api.SetSetting($"ConnectionSecrets:{name}:TrustServerCertificate", trustServerCertificate ? "true" : "false");
    }

    private Task<string> RegisterPostgreSqlAsync(HttpClient client, string secret, string catalog = TargetDatabases.PostgreSqlCatalog)
        => InventoryApi.RegisterAsync(client, Payload("postgresql", targets.PostgreSqlHost, targets.PostgreSqlPort, catalog, secret));

    private Task<string> RegisterSqlServerAsync(HttpClient client, string secret, string catalog = TargetDatabases.SqlServerCatalog)
        => InventoryApi.RegisterAsync(client, Payload("sqlserver", targets.SqlServerHost, targets.SqlServerPort, catalog, secret));

    private static Dictionary<string, object?> Payload(string engine, string host, int port, string catalog, string? secret)
        => InventoryApi.SalesProduction(payload =>
        {
            payload["name"] = $"{engine} {catalog} {secret}";
            payload["engine"] = engine;
            payload["host"] = host;
            payload["port"] = port;
            payload["catalog"] = catalog;
            payload["connectionSecret"] = secret;
        });

    private static async Task<JsonElement> CheckAsync(HttpClient client, string database)
    {
        using var response = await client.PostAsync($"{database}/connection-check", content: null, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private async Task<string> DumpInventoryAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var dataSource = scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();
        await using var command = dataSource.CreateCommand("SELECT coalesce(string_agg(row_to_json(d)::text, ''), '') FROM inventory.databases d");
        return (string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
