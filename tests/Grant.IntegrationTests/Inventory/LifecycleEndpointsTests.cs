using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grant.IntegrationTests.Inventory;

public sealed class LifecycleEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Databases = InventoryApi.Databases;
    private const string Admin = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;
    private const string UnknownDatabase = $"{Databases}/0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f";

    private static readonly object EditedSales = new
    {
        name = "Sales (EU)",
        environment = "staging",
        hosting = "amazon-rds",
        host = "sales.cluster.eu-west-1.rds.amazonaws.com",
        port = 5433,
        catalog = "sales_eu",
        connectionSecret = "sales-eu",
    };

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        using var client = api.CreateClient(Admin, AdminRole);
        await InventoryApi.DefineEnvironmentAsync(client, "production", "production");
        await InventoryApi.DefineEnvironmentAsync(client, "staging", "non-production");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EditDatabase_should_change_the_attributes()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        var response = await client.PutAsJsonAsync(database, EditedSales, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var details = await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken);
        details.GetProperty("name").GetString().Should().Be("Sales (EU)");
        details.GetProperty("environmentKind").GetString().Should().Be("non-production");
        details.GetProperty("hosting").GetString().Should().Be("amazon-rds");
        details.GetProperty("port").GetInt32().Should().Be(5433);
        details.GetProperty("engine").GetString().Should().Be("postgresql");
        details.GetProperty("connectionSecret").GetString().Should().Be("sales-eu");
    }

    [Fact]
    public async Task EditDatabase_should_return_conflict_when_another_database_has_the_endpoint()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        await InventoryApi.RegisterAsync(client, InventoryApi.SalesStaging());

        var response = await client.PutAsJsonAsync(
            database,
            new { name = "Sales", environment = "production", hosting = "self-managed", host = "sales-db.staging.example", port = 1433, catalog = "sales", connectionSecret = (string?)null },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task EditDatabase_should_return_bad_request_when_environment_is_not_defined()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        var response = await client.PutAsJsonAsync(
            database,
            new { name = "Sales", environment = "qa", hosting = "self-managed", host = "sales-db", port = 5432, catalog = "sales", connectionSecret = (string?)null },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EditDatabase_should_return_not_found_when_id_is_unknown()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PutAsJsonAsync(UnknownDatabase, EditedSales, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EditDatabase_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var owner = api.CreateClient("carol");

        var response = await owner.PutAsJsonAsync(database, EditedSales, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RetireDatabase_should_list_the_database_apart()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        api.Clock.Advance(TimeSpan.FromHours(1));

        var response = await client.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var active = await client.GetFromJsonAsync<JsonElement>(Databases, TestContext.Current.CancellationToken);
        active.GetArrayLength().Should().Be(0);
        var retired = await client.GetFromJsonAsync<JsonElement>($"{Databases}?status=retired", TestContext.Current.CancellationToken);
        retired.GetArrayLength().Should().Be(1);
        retired[0].GetProperty("retiredAt").GetDateTimeOffset().Should().Be(GrantApiFactory.Now.AddHours(1));
    }

    [Fact]
    public async Task RetireDatabase_should_return_conflict_when_database_is_already_retired()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        await client.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);

        var response = await client.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RetireDatabase_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var owner = api.CreateClient("carol");

        var response = await owner.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RetireDatabase_should_return_not_found_when_id_is_unknown()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsync($"{UnknownDatabase}/retire", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EditDatabase_should_return_conflict_when_database_is_retired()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        await client.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);

        var response = await client.PutAsJsonAsync(database, EditedSales, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var details = await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken);
        details.GetProperty("name").GetString().Should().Be("Sales (production)");
    }

    [Fact]
    public async Task ChangeOwners_should_return_conflict_when_database_is_retired()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        await client.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);

        var response = await client.PutAsJsonAsync(
            $"{database}/owners",
            new { users = new[] { "mallory" }, groups = Array.Empty<string>() },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RegisterDatabase_should_accept_the_endpoint_of_a_retired_database()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        await client.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);

        var response = await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ListDatabases_should_show_other_users_only_the_databases_they_could_request()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        await InventoryApi.RegisterAsync(admin, InventoryApi.SalesStaging());
        var retired = await InventoryApi.RegisterAsync(
            admin,
            InventoryApi.SalesProduction(payload => { payload["name"] = "Old sales"; payload["catalog"] = "sales_old"; }));
        await admin.PostAsync($"{retired}/retire", content: null, TestContext.Current.CancellationToken);
        using var reader = api.CreateClient("bob");

        var databases = await reader.GetFromJsonAsync<JsonElement>(Databases, TestContext.Current.CancellationToken);

        databases.EnumerateArray().Select(database => database.GetProperty("name").GetString())
            .Should().Equal("Sales (production)");
    }

    [Fact]
    public async Task ListDatabases_should_return_forbidden_when_a_user_asks_for_retired_databases()
    {
        using var reader = api.CreateClient("bob");

        var response = await reader.GetAsync($"{Databases}?status=retired", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListDatabases_should_return_bad_request_when_status_is_unknown()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.GetAsync($"{Databases}?status=deleted", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetDatabase_should_return_not_found_to_a_user_when_database_is_retired()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        await admin.PostAsync($"{database}/retire", content: null, TestContext.Current.CancellationToken);
        using var reader = api.CreateClient("bob");

        var response = await reader.GetAsync(database, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.GetAsync(database, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetDatabase_should_return_not_found_to_a_user_when_database_has_no_owner()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesStaging());
        using var reader = api.CreateClient("bob");

        var response = await reader.GetAsync(database, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
