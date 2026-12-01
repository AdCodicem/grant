using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grant.IntegrationTests.Inventory;

public sealed class DatabasesEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Databases = InventoryApi.Databases;
    private const string Admin = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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
    public async Task RegisterDatabase_should_return_created_when_payload_is_valid()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();
        var details = await client.GetFromJsonAsync<JsonElement>(response.Headers.Location, Json, TestContext.Current.CancellationToken);
        details.GetProperty("name").GetString().Should().Be("Sales (production)");
        details.GetProperty("engine").GetString().Should().Be("postgresql");
        details.GetProperty("environmentKind").GetString().Should().Be("production");
        details.GetProperty("hosting").GetString().Should().Be("self-managed");
        details.GetProperty("createdBy").GetString().Should().Be(Admin);
        details.GetProperty("createdAt").GetDateTimeOffset().Should().Be(GrantApiFactory.Now);
    }

    [Fact]
    public async Task RegisterDatabase_should_return_conflict_when_endpoint_and_catalog_are_already_registered()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);

        var response = await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_port_is_out_of_range()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(
            Databases,
            InventoryApi.SalesProduction(payload => payload["port"] = 70000),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_environment_is_not_defined()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(
            Databases,
            InventoryApi.SalesProduction(payload => payload["environment"] = "qa"),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json, TestContext.Current.CancellationToken);
        problem.GetProperty("errors").TryGetProperty("environment", out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("hosting", "on-premises")]
    [InlineData("hosting", 1)]
    [InlineData("engine", "mysql")]
    [InlineData("engine", "PostgreSql")]
    [InlineData("engine", 1)]
    public async Task RegisterDatabase_should_return_bad_request_when_an_enum_value_is_unknown(string property, object value)
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(
            Databases,
            InventoryApi.SalesProduction(payload => payload[property] = value),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("hosting")]
    [InlineData("engine")]
    [InlineData("host")]
    public async Task RegisterDatabase_should_return_bad_request_when_a_member_is_missing(string property)
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(
            Databases,
            InventoryApi.SalesProduction(payload => payload.Remove(property)),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RegisterDatabase_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var client = api.CreateClient("bob");

        var response = await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_the_anti_forgery_header_is_missing()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        client.DefaultRequestHeaders.Remove("X-CSRF");

        var response = await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);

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
        await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);
        await client.PostAsJsonAsync(Databases, InventoryApi.SalesStaging(), TestContext.Current.CancellationToken);

        var databases = await client.GetFromJsonAsync<JsonElement>($"{Databases}?environment=staging", Json, TestContext.Current.CancellationToken);

        databases.GetArrayLength().Should().Be(1);
        databases[0].GetProperty("name").GetString().Should().Be("Sales (staging)");
    }

    [Fact]
    public async Task ListDatabases_should_return_only_the_requested_kind()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);
        await client.PostAsJsonAsync(Databases, InventoryApi.SalesStaging(), TestContext.Current.CancellationToken);

        var databases = await client.GetFromJsonAsync<JsonElement>($"{Databases}?kind=non-production", Json, TestContext.Current.CancellationToken);

        databases.GetArrayLength().Should().Be(1);
        databases[0].GetProperty("name").GetString().Should().Be("Sales (staging)");
        databases[0].GetProperty("environmentKind").GetString().Should().Be("non-production");
        databases[0].GetProperty("hosting").GetString().Should().Be("azure");
    }

    [Theory]
    [InlineData("NonProduction")]
    [InlineData("2")]
    [InlineData("test")]
    public async Task ListDatabases_should_return_bad_request_when_kind_is_not_a_wire_name(string kind)
    {
        using var client = api.CreateClient("bob");

        var response = await client.GetAsync($"{Databases}?kind={kind}", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ListDatabases_should_follow_a_reclassified_environment()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        await client.PostAsJsonAsync(Databases, InventoryApi.SalesProduction(), TestContext.Current.CancellationToken);

        await InventoryApi.DefineEnvironmentAsync(client, "production", "non-production");

        var databases = await client.GetFromJsonAsync<JsonElement>($"{Databases}?kind=non-production", Json, TestContext.Current.CancellationToken);
        databases.GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task GetDatabase_should_return_not_found_when_id_is_unknown()
    {
        using var client = api.CreateClient("bob");

        var response = await client.GetAsync($"{Databases}/0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
