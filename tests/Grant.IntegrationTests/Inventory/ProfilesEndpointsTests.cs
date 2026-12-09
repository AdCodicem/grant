using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests.Inventory;

public sealed class ProfilesEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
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
    public async Task RegisterDatabase_should_keep_the_profiles_in_their_order()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction(payload => payload["profiles"] = new[] { "admin", "read", "admin" }));

        var details = await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken);
        Profiles(details).Should().Equal("read", "admin");
        var databases = await client.GetFromJsonAsync<JsonElement>(InventoryApi.Databases, TestContext.Current.CancellationToken);
        Profiles(databases[0]).Should().Equal("read", "admin");
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_no_profile_is_offered()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        using var response = await client.PostAsJsonAsync(
            InventoryApi.Databases,
            InventoryApi.SalesProduction(payload => payload["profiles"] = Array.Empty<string>()),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("errors").TryGetProperty("profiles", out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("superuser")]
    [InlineData("Read")]
    [InlineData(null)]
    public async Task RegisterDatabase_should_return_bad_request_when_a_profile_is_unknown(string? profile)
    {
        using var client = api.CreateClient(Admin, AdminRole);

        using var response = await client.PostAsJsonAsync(
            InventoryApi.Databases,
            InventoryApi.SalesProduction(payload => payload["profiles"] = new[] { "read", profile }),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RegisterDatabase_should_return_bad_request_when_profiles_are_missing()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        using var response = await client.PostAsJsonAsync(
            InventoryApi.Databases,
            InventoryApi.SalesProduction(payload => payload.Remove("profiles")),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangeProfiles_should_replace_the_profiles()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        var read = await InventoryApi.TagAsync(client, database);

        using var response = await InventoryApi.PutAsync(client, $"{database}/profiles", new { profiles = new[] { "admin", "write" } }, read);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Profiles(body).Should().Equal("write", "admin");
        var saved = $"\"{body.GetProperty("version").GetString()}\"";
        saved.Should().NotBe(read).And.Be(response.Headers.ETag!.Tag);
        var details = await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken);
        Profiles(details).Should().Equal("write", "admin");
        details.GetProperty("modifiedAt").GetDateTimeOffset().Should().Be(GrantApiFactory.Now.AddMinutes(5));
    }

    [Fact]
    public async Task ChangeProfiles_should_return_precondition_failed_when_the_version_is_stale()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);
        (await InventoryApi.PutAsync(client, $"{database}/profiles", new { profiles = new[] { "read" } }, read)).EnsureSuccessStatusCode();

        using var response = await InventoryApi.PutAsync(client, $"{database}/profiles", new { profiles = new[] { "admin" } }, read);

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        Profiles(await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken)).Should().Equal("read");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("*")]
    [InlineData("W/\"731\"")]
    public async Task ChangeProfiles_should_return_precondition_required_when_no_version_is_named(string? ifMatch)
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PutAsync(client, $"{database}/profiles", new { profiles = new[] { "admin" } }, ifMatch);

        response.StatusCode.Should().Be((HttpStatusCode)428);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        Profiles(await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken)).Should().Equal("read", "write");
    }

    [Fact]
    public async Task ChangeProfiles_should_return_bad_request_when_no_profile_is_offered()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await client.PutAsJsonAsync($"{database}/profiles", new { profiles = Array.Empty<string>() }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Profiles(await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken)).Should().Equal("read", "write");
    }

    [Fact]
    public async Task ChangeProfiles_should_return_forbidden_when_user_is_not_an_inventory_administrator()
    {
        using var admin = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var owner = api.CreateClient("carol");

        using var response = await owner.PutAsJsonAsync($"{database}/profiles", new { profiles = new[] { "admin" } }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        Profiles(await admin.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken)).Should().Equal("read", "write");
    }

    [Fact]
    public async Task ChangeProfiles_should_return_conflict_when_database_is_retired()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        await InventoryApi.RetireAsync(client, database);

        using var response = await client.PutAsJsonAsync($"{database}/profiles", new { profiles = new[] { "admin" } }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ChangeProfiles_should_return_not_found_when_database_does_not_exist()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        using var response = await client.PutAsJsonAsync(
            $"{InventoryApi.Databases}/{DatabaseId.New(GrantApiFactory.Now)}/profiles",
            new { profiles = new[] { "read" } },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetRequestableDatabase_should_tell_access_the_state_kind_owners_and_profiles()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var production = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var staging = await InventoryApi.RegisterAsync(client, InventoryApi.SalesStaging());
        await InventoryApi.RetireAsync(client, staging);

        await using var scope = api.Services.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var found = await sender.Send(new GetRequestableDatabase(IdOf(production)), TestContext.Current.CancellationToken);
        var retired = await sender.Send(new GetRequestableDatabase(IdOf(staging)), TestContext.Current.CancellationToken);
        var missing = await sender.Send(new GetRequestableDatabase(DatabaseId.New(GrantApiFactory.Now)), TestContext.Current.CancellationToken);

        found.Should().NotBeNull();
        found!.Name.Should().Be("Sales (production)");
        found.Engine.Should().Be(DatabaseEngine.PostgreSql);
        found.EnvironmentKind.Should().Be(EnvironmentKind.Production);
        found.OwnerUsers.Should().Equal(UserId.Create("carol"));
        found.OwnerGroups.Should().Equal(GroupName.Create("sales-dba"));
        found.Profiles.Should().Equal(AccessProfile.Read, AccessProfile.Write);
        found.IsRequestable.Should().BeTrue();
        retired!.IsRetired.Should().BeTrue();
        retired.EnvironmentKind.Should().Be(EnvironmentKind.NonProduction);
        missing.Should().BeNull();
    }

    [Fact]
    public async Task ListRequestableDatabases_should_return_the_databases_that_exist()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var production = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var staging = await InventoryApi.RegisterAsync(client, InventoryApi.SalesStaging());

        await using var scope = api.Services.CreateAsyncScope();
        var databases = await scope.ServiceProvider.GetRequiredService<ISender>().Send(
            new ListRequestableDatabases([IdOf(production), IdOf(staging), IdOf(production), DatabaseId.New(GrantApiFactory.Now)]),
            TestContext.Current.CancellationToken);

        databases.Select(database => database.Id).Should().BeEquivalentTo([IdOf(production), IdOf(staging)]);
    }

    [Fact]
    public async Task ListOwnedDatabases_should_return_the_governed_databases_a_user_or_their_groups_own()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var production = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var staging = await InventoryApi.RegisterAsync(client, InventoryApi.SalesStaging(payload =>
            payload["owners"] = new { users = new[] { "dave" }, groups = new[] { "support" } }));
        var retired = await InventoryApi.RegisterAsync(client, InventoryApi.SalesStaging(payload =>
        {
            payload["host"] = "old-sales.staging.example";
            payload["owners"] = new { users = new[] { "carol" }, groups = Array.Empty<string>() };
        }));
        await InventoryApi.RetireAsync(client, retired);

        await using var scope = api.Services.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var carol = await sender.Send(new ListOwnedDatabases(UserId.Create("carol"), []), TestContext.Current.CancellationToken);
        var supportMember = await sender.Send(new ListOwnedDatabases(UserId.Create("bob"), [GroupName.Create("support"), GroupName.Create("sales-dba")]), TestContext.Current.CancellationToken);
        var stranger = await sender.Send(new ListOwnedDatabases(UserId.Create("mallory"), [GroupName.Create("marketing")]), TestContext.Current.CancellationToken);

        carol.Select(database => database.Id).Should().Equal(IdOf(production));
        supportMember.Select(database => database.Id).Should().Equal(IdOf(production), IdOf(staging));
        stranger.Should().BeEmpty();
    }

    private static DatabaseId IdOf(string route) => DatabaseId.Parse(route[(route.LastIndexOf('/') + 1)..], provider: null);

    private static string?[] Profiles(JsonElement element)
        => [.. element.GetProperty("profiles").EnumerateArray().Select(profile => profile.GetString())];
}
