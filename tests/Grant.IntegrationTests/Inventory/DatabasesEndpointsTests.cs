using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grant.IntegrationTests.Inventory;

public sealed class DatabasesEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Databases = "/api/inventory/databases";
    private const string Admin = "alice";
    private const string AdminRole = "grant-inventory-admin";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly object SalesProduction = new
    {
        name = "Sales (production)",
        engine = "PostgreSql",
        environment = "production",
        host = "sales-db.internal.example",
        port = 5432,
        catalog = "sales",
    };

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RegisterDatabase_should_return_created_when_payload_is_valid()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(Databases, SalesProduction, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();
        var details = await client.GetFromJsonAsync<JsonElement>(response.Headers.Location, Json, TestContext.Current.CancellationToken);
        details.GetProperty("name").GetString().Should().Be("Sales (production)");
        details.GetProperty("engine").GetString().Should().Be("PostgreSql");
        details.GetProperty("createdBy").GetString().Should().Be(Admin);
        details.GetProperty("createdAt").GetDateTimeOffset().Should().Be(GrantApiFactory.Now);
    }

    [Fact]
    public async Task RegisterDatabase_should_return_conflict_when_endpoint_and_catalog_are_already_registered()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        await client.PostAsJsonAsync(Databases, SalesProduction, TestContext.Current.CancellationToken);

        var response = await client.PostAsJsonAsync(Databases, SalesProduction, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_port_is_out_of_range()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(
            Databases,
            new { name = "Sales", engine = "PostgreSql", environment = "production", host = "sales-db", port = 70000, catalog = "sales" },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task RegisterDatabase_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var client = api.CreateClient("bob");

        var response = await client.PostAsJsonAsync(Databases, SalesProduction, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_the_anti_forgery_header_is_missing()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        client.DefaultRequestHeaders.Remove("X-CSRF");

        var response = await client.PostAsJsonAsync(Databases, SalesProduction, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ListDatabases_should_return_unauthorized_when_anonymous()
    {
        using var client = api.CreateClient(subject: null);

        var response = await client.GetAsync(Databases, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ListDatabases_should_return_only_the_requested_environment()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        await client.PostAsJsonAsync(Databases, SalesProduction, TestContext.Current.CancellationToken);
        await client.PostAsJsonAsync(
            Databases,
            new { name = "Sales (staging)", engine = "SqlServer", environment = "staging", host = "sales-db.staging.example", port = 1433, catalog = "sales" },
            TestContext.Current.CancellationToken);

        var databases = await client.GetFromJsonAsync<JsonElement>($"{Databases}?environment=staging", Json, TestContext.Current.CancellationToken);

        databases.GetArrayLength().Should().Be(1);
        databases[0].GetProperty("name").GetString().Should().Be("Sales (staging)");
    }

    [Fact]
    public async Task GetDatabase_should_return_not_found_when_id_is_unknown()
    {
        using var client = api.CreateClient("bob");

        var response = await client.GetAsync($"{Databases}/0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
