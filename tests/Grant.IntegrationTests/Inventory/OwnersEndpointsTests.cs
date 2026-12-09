using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grant.IntegrationTests.Inventory;

public sealed class OwnersEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Admin = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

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
    public async Task RegisterDatabase_should_keep_the_owners()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        var details = await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken);
        Users(details.GetProperty("owners")).Should().Equal("carol");
        Groups(details.GetProperty("owners")).Should().Equal("sales-dba");
    }

    [Fact]
    public async Task ListDatabases_should_return_the_owners()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        var databases = await client.GetFromJsonAsync<JsonElement>(InventoryApi.Databases, TestContext.Current.CancellationToken);

        Users(databases[0].GetProperty("owners")).Should().Equal("carol");
        Groups(databases[0].GetProperty("owners")).Should().Equal("sales-dba");
    }

    [Fact]
    public async Task ChangeOwners_should_replace_the_owners()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        api.Clock.Advance(TimeSpan.FromMinutes(5));

        var response = await InventoryApi.PutAsync(
            client,
            $"{database}/owners",
            new { users = new[] { "dave", "erin", "dave" }, groups = Array.Empty<string>() },
            await InventoryApi.TagAsync(client, database));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var details = await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken);
        Users(details.GetProperty("owners")).Should().Equal("dave", "erin");
        Groups(details.GetProperty("owners")).Should().BeEmpty();
        details.GetProperty("modifiedBy").GetString().Should().Be(Admin);
        details.GetProperty("modifiedAt").GetDateTimeOffset().Should().Be(GrantApiFactory.Now.AddMinutes(5));
    }

    [Fact]
    public async Task ChangeOwners_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var owner = api.CreateClient("carol");

        var response = await owner.PutAsJsonAsync(
            $"{database}/owners",
            new { users = new[] { "carol", "mallory" }, groups = Array.Empty<string>() },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var details = await admin.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken);
        Users(details.GetProperty("owners")).Should().Equal("carol");
    }

    [Fact]
    public async Task ChangeOwners_should_return_not_found_when_id_is_unknown()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PutAsJsonAsync(
            $"{InventoryApi.Databases}/0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f/owners",
            new { users = new[] { "dave" }, groups = Array.Empty<string>() },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("""{ "users": ["with space"], "groups": [] }""")]
    [InlineData("""{ "users": [], "groups": ["line\nbreak"] }""")]
    [InlineData("""{ "users": [] }""")]
    [InlineData("""{ "users": null, "groups": [] }""")]
    public async Task ChangeOwners_should_return_bad_request_when_an_owner_is_invalid(string body)
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        var response = await client.PutAsync($"{database}/owners", content, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangeOwners_should_return_bad_request_when_there_are_too_many_owners()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        var response = await client.PutAsJsonAsync(
            $"{database}/owners",
            new { users = Enumerable.Range(0, 51).Select(index => $"user-{index}").ToArray(), groups = Array.Empty<string>() },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("errors").TryGetProperty("owners", out _).Should().BeTrue();
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_owners_are_missing()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var response = await client.PostAsJsonAsync(
            InventoryApi.Databases,
            InventoryApi.SalesProduction(payload => payload.Remove("owners")),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static IEnumerable<string?> Users(JsonElement owners)
        => owners.GetProperty("users").EnumerateArray().Select(user => user.GetString());

    private static IEnumerable<string?> Groups(JsonElement owners)
        => owners.GetProperty("groups").EnumerateArray().Select(group => group.GetString());
}
