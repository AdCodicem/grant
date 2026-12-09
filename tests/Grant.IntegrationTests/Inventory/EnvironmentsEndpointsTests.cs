using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Grant.IntegrationTests.Inventory;

public sealed class EnvironmentsEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Environments = InventoryApi.Environments;
    private const string Admin = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task DefineEnvironment_should_return_created_when_environment_is_new()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PutAsJsonAsync($"{Environments}/Staging-EU", new { kind = "non-production" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location!.ToString().Should().Be($"{Environments}/staging-eu");
        var environment = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        environment.GetProperty("name").GetString().Should().Be("staging-eu");
        environment.GetProperty("kind").GetString().Should().Be("non-production");
    }

    [Fact]
    public async Task DefineEnvironment_should_change_the_kind_when_environment_exists()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        await InventoryApi.DefineEnvironmentAsync(client, "demo", "non-production");

        var response = await InventoryApi.PutAsync(
            client, $"{Environments}/demo", new { kind = "production" }, await InventoryApi.EnvironmentTagAsync(client, "demo"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var environments = await client.GetFromJsonAsync<JsonElement>(Environments, TestContext.Current.CancellationToken);
        environments.GetArrayLength().Should().Be(1);
        environments[0].GetProperty("kind").GetString().Should().Be("production");
    }

    [Theory]
    [InlineData("""{ "kind": "prod" }""")]
    [InlineData("""{ "kind": "Production" }""")]
    [InlineData("""{ "kind": 1 }""")]
    [InlineData("{}")]
    public async Task DefineEnvironment_should_return_bad_request_when_kind_is_invalid(string body)
    {
        using var client = api.CreateClient(Admin, AdminRole);
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await client.PutAsync($"{Environments}/demo", content, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DefineEnvironment_should_return_bad_request_when_slug_is_invalid()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PutAsJsonAsync($"{Environments}/prod_1", new { kind = "production" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DefineEnvironment_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var client = api.CreateClient("bob");

        var response = await client.PutAsJsonAsync($"{Environments}/demo", new { kind = "production" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListEnvironments_should_return_them_by_slug()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        await InventoryApi.DefineEnvironmentAsync(admin, "staging", "non-production");
        await InventoryApi.DefineEnvironmentAsync(admin, "production", "production");
        using var reader = api.CreateClient("bob");

        var environments = await reader.GetFromJsonAsync<JsonElement>(Environments, TestContext.Current.CancellationToken);

        environments.EnumerateArray().Select(environment => environment.GetProperty("name").GetString())
            .Should().Equal("production", "staging");
    }
}
