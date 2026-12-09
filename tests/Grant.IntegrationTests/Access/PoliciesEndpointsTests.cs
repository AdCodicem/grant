using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Grant.IntegrationTests.Inventory;

namespace Grant.IntegrationTests.Access;

public sealed class PoliciesEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Policies = "/api/access/policies";
    private const string Admin = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    // Owners of Sales (production): carol by name, the sales-dba group.
    private const string Owner = "carol";

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        using var client = api.CreateClient(Admin, AdminRole);
        await InventoryApi.DefineEnvironmentAsync(client, "production", "production");
        await InventoryApi.DefineEnvironmentAsync(client, "staging", "non-production");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static object Policy(int approvals = 2, string maxDuration = "04:00:00", object? autoApproval = null)
        => new { approvals, maxDuration, autoApproval };

    private static string PolicyOf(string database) => $"/api/access/databases/{database.Split('/')[^1]}/policy";

    private HttpClient Client(string subject, string? groups = null, params string[] roles)
    {
        var client = api.CreateClient(subject, roles);
        if (groups is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.GroupsHeader, groups);
        }

        return client;
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, string route, object body, string? version = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, route) { Content = JsonContent.Create(body) };
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        return await client.SendAsync(request, Cancellation);
    }

    private static async Task<HttpResponseMessage> DeleteAsync(HttpClient client, string route, string? version = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, route);
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        return await client.SendAsync(request, Cancellation);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
        => await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);

    [Fact]
    public async Task ListKindPolicies_should_return_the_defaults_when_no_one_changed_them()
    {
        using var client = Client("dave");

        var policies = await client.GetFromJsonAsync<JsonElement>(Policies, Cancellation);

        policies.GetArrayLength().Should().Be(2);
        var production = policies.EnumerateArray().Single(policy => policy.GetProperty("kind").GetString() == "production");
        production.GetProperty("approvals").GetInt32().Should().Be(1);
        production.GetProperty("maxDuration").GetString().Should().Be("08:00:00");
        production.GetProperty("autoApproval").ValueKind.Should().Be(JsonValueKind.Null);
        production.GetProperty("isDefault").GetBoolean().Should().BeTrue();
        production.GetProperty("version").ValueKind.Should().Be(JsonValueKind.Null);
        var nonProduction = policies.EnumerateArray().Single(policy => policy.GetProperty("kind").GetString() == "non-production");
        nonProduction.GetProperty("maxDuration").GetString().Should().Be("7.00:00:00");
        nonProduction.GetProperty("autoApproval").GetProperty("upTo").GetString().Should().Be("read");
        nonProduction.GetProperty("autoApproval").GetProperty("maxDuration").GetString().Should().Be("1.00:00:00");
    }

    [Fact]
    public async Task ChangeKindPolicy_should_store_the_policy_and_return_its_version()
    {
        using var client = Client(Admin, roles: AdminRole);

        using var response = await PutAsync(client, $"{Policies}/production", Policy(autoApproval: new { upTo = "read", maxDuration = "01:00:00" }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.ETag.Should().NotBeNull();
        var policy = await BodyAsync(response);
        policy.GetProperty("approvals").GetInt32().Should().Be(2);
        policy.GetProperty("isDefault").GetBoolean().Should().BeFalse();
        policy.GetProperty("modifiedBy").GetString().Should().Be(Admin);
        $"\"{policy.GetProperty("version").GetString()}\"".Should().Be(response.Headers.ETag!.Tag);
        var policies = await client.GetFromJsonAsync<JsonElement>(Policies, Cancellation);
        policies.EnumerateArray().Single(p => p.GetProperty("kind").GetString() == "production")
            .GetProperty("maxDuration").GetString().Should().Be("04:00:00");
    }

    [Fact]
    public async Task ChangeKindPolicy_should_return_forbidden_when_the_caller_is_not_an_administrator()
    {
        using var client = Client(Owner, "sales-dba");

        using var response = await PutAsync(client, $"{Policies}/production", Policy());

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangeKindPolicy_should_return_not_found_when_the_kind_is_unknown()
    {
        using var client = Client(Admin, roles: AdminRole);

        using var response = await PutAsync(client, $"{Policies}/sandbox", Policy());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ChangeKindPolicy_should_require_and_check_the_version_once_the_policy_was_changed()
    {
        using var client = Client(Admin, roles: AdminRole);
        using var first = await PutAsync(client, $"{Policies}/production", Policy());
        var version = (await BodyAsync(first)).GetProperty("version").GetString()!;

        using var missing = await PutAsync(client, $"{Policies}/production", Policy(approvals: 1));
        using var current = await PutAsync(client, $"{Policies}/production", Policy(approvals: 1), version);
        using var stale = await PutAsync(client, $"{Policies}/production", Policy(approvals: 2), version);

        missing.StatusCode.Should().Be((HttpStatusCode)428);
        current.StatusCode.Should().Be(HttpStatusCode.OK);
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task ChangeKindPolicy_should_return_precondition_failed_when_a_version_names_a_default_policy()
    {
        using var client = Client(Admin, roles: AdminRole);

        using var response = await PutAsync(client, $"{Policies}/production", Policy(), version: "123");

        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
    }

    [Theory]
    [InlineData(3, "04:00:00")]
    [InlineData(0, "04:00:00")]
    [InlineData(1, "00:10:00")]
    [InlineData(1, "91.00:00:00")]
    [InlineData(1, "04:00:30")]
    public async Task ChangeKindPolicy_should_return_bad_request_when_a_rule_is_out_of_bounds(int approvals, string maxDuration)
    {
        using var client = Client(Admin, roles: AdminRole);

        using var response = await PutAsync(client, $"{Policies}/production", Policy(approvals, maxDuration));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangeKindPolicy_should_return_bad_request_when_the_auto_approval_lasts_longer_than_the_longest_duration()
    {
        using var client = Client(Admin, roles: AdminRole);

        using var response = await PutAsync(client, $"{Policies}/production", Policy(maxDuration: "04:00:00", autoApproval: new { upTo = "read", maxDuration = "05:00:00" }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors").TryGetProperty("autoApproval.maxDuration", out _).Should().BeTrue();
    }

    [Fact]
    public async Task GetDatabasePolicy_should_follow_the_kind_until_the_database_has_its_own()
    {
        using var admin = Client(Admin, roles: AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var kind = await PutAsync(admin, $"{Policies}/production", Policy(approvals: 2, maxDuration: "02:00:00"));
        using var reader = Client("dave");

        var policy = await reader.GetFromJsonAsync<JsonElement>(PolicyOf(database), Cancellation);

        policy.GetProperty("source").GetString().Should().Be("environment-kind");
        policy.GetProperty("environmentKind").GetString().Should().Be("production");
        policy.GetProperty("approvals").GetInt32().Should().Be(2);
        policy.GetProperty("maxDuration").GetString().Should().Be("02:00:00");
        policy.GetProperty("version").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task ChangeDatabasePolicy_should_let_an_owner_by_group_give_the_database_its_own_policy()
    {
        using var admin = Client(Admin, roles: AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var owner = Client("erin", "sales-dba");

        using var response = await PutAsync(owner, PolicyOf(database), Policy(approvals: 1, maxDuration: "1.00:00:00"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.ETag.Should().NotBeNull();
        var policy = await owner.GetFromJsonAsync<JsonElement>(PolicyOf(database), Cancellation);
        policy.GetProperty("source").GetString().Should().Be("database");
        policy.GetProperty("maxDuration").GetString().Should().Be("1.00:00:00");
        policy.GetProperty("modifiedBy").GetString().Should().Be("erin");
    }

    [Fact]
    public async Task ChangeDatabasePolicy_should_return_forbidden_when_the_caller_does_not_own_the_database()
    {
        using var admin = Client(Admin, roles: AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var other = Client("dave", "hr-dba");

        using var response = await PutAsync(other, PolicyOf(database), Policy());

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangeDatabasePolicy_should_return_not_found_when_the_database_is_unknown()
    {
        using var admin = Client(Admin, roles: AdminRole);

        using var response = await PutAsync(admin, PolicyOf(Guid.CreateVersion7().ToString()), Policy());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ChangeDatabasePolicy_should_return_conflict_when_the_database_is_retired()
    {
        using var admin = Client(Admin, roles: AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var retired = await admin.PostAsync($"{database}/retire", content: null, Cancellation);
        retired.EnsureSuccessStatusCode();

        using var response = await PutAsync(admin, PolicyOf(database), Policy());

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ChangeDatabasePolicy_should_require_and_check_the_version_once_the_database_has_its_own_policy()
    {
        using var admin = Client(Admin, roles: AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var owner = Client(Owner);
        using var first = await PutAsync(owner, PolicyOf(database), Policy());
        var version = (await BodyAsync(first)).GetProperty("version").GetString()!;

        using var missing = await PutAsync(owner, PolicyOf(database), Policy(approvals: 1));
        using var current = await PutAsync(owner, PolicyOf(database), Policy(approvals: 1), version);
        using var stale = await PutAsync(owner, PolicyOf(database), Policy(approvals: 2), version);

        missing.StatusCode.Should().Be((HttpStatusCode)428);
        current.StatusCode.Should().Be(HttpStatusCode.OK);
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task RemoveDatabasePolicy_should_make_the_database_follow_its_kind_again()
    {
        using var admin = Client(Admin, roles: AdminRole);
        var database = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        using var owner = Client(Owner);
        using var changed = await PutAsync(owner, PolicyOf(database), Policy());
        var version = (await BodyAsync(changed)).GetProperty("version").GetString()!;

        using var missing = await DeleteAsync(owner, PolicyOf(database));
        using var removed = await DeleteAsync(owner, PolicyOf(database), version);
        using var again = await DeleteAsync(owner, PolicyOf(database), version);

        missing.StatusCode.Should().Be((HttpStatusCode)428);
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        var policy = await BodyAsync(removed);
        policy.GetProperty("source").GetString().Should().Be("environment-kind");
        policy.GetProperty("maxDuration").GetString().Should().Be("08:00:00");
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Policies_should_refuse_a_change_without_the_csrf_header()
    {
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.SubjectHeader, Admin);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RolesHeader, AdminRole);

        using var response = await PutAsync(client, $"{Policies}/production", Policy());

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
