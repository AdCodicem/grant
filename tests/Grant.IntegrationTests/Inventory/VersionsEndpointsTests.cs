using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Grant.IntegrationTests.Inventory;

/// <summary>
/// Concurrent changes across a read and a save (#58): every read answers a version, every change
/// sends it back in <c>If-Match</c>; without one it answers <c>428</c>, with another one <c>412</c>.
/// </summary>
public sealed class VersionsEndpointsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Databases = InventoryApi.Databases;
    private const string Environments = InventoryApi.Environments;
    private const string Admin = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    private static readonly object EditedSales = Edit("Sales (EU)");

    private static readonly object NewOwners = new { users = new[] { "dave" }, groups = Array.Empty<string>() };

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
    public async Task GetDatabase_should_answer_its_version_as_a_strong_etag()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await client.GetAsync(database, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var version = (await Body(response)).GetProperty("version").GetString();
        version.Should().MatchRegex("^[1-9][0-9]*$");
        response.Headers.ETag!.IsWeak.Should().BeFalse();
        response.Headers.ETag.Tag.Should().Be($"\"{version}\"");
    }

    [Fact]
    public async Task ListDatabases_should_return_the_version_of_each_database()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        var databases = await client.GetFromJsonAsync<JsonElement>(Databases, TestContext.Current.CancellationToken);

        Tag(databases[0]).Should().Be(await InventoryApi.TagAsync(client, database));
    }

    [Fact]
    public async Task ListEnvironments_should_return_the_version_of_each_environment()
    {
        using var reader = api.CreateClient("bob");

        var environments = await reader.GetFromJsonAsync<JsonElement>(Environments, TestContext.Current.CancellationToken);

        environments.EnumerateArray().Select(environment => environment.GetProperty("version").GetString())
            .Should().AllSatisfy(version => version.Should().MatchRegex("^[1-9][0-9]*$"));
    }

    [Fact]
    public async Task EditDatabase_should_return_the_new_version_when_the_version_is_current()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);

        using var response = await InventoryApi.PutAsync(client, database, EditedSales, read);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = Tag(await Body(response));
        saved.Should().NotBe(read);
        response.Headers.ETag!.Tag.Should().Be(saved);
        (await InventoryApi.TagAsync(client, database)).Should().Be(saved);
    }

    [Fact]
    public async Task EditDatabase_should_return_precondition_failed_when_the_version_is_stale()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);
        (await InventoryApi.PutAsync(client, database, EditedSales, read)).EnsureSuccessStatusCode();

        using var response = await InventoryApi.PutAsync(client, database, Edit("Sales (US)"), read);

        await ShouldBeStale(response);
        (await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken))
            .GetProperty("name").GetString().Should().Be("Sales (EU)");
    }

    [Theory]
    // If-Match values that name no single version: absent, empty, any, unquoted, weak, a list.
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("731")]
    [InlineData("W/\"731\"")]
    [InlineData("\"731\", \"732\"")]
    public async Task EditDatabase_should_return_precondition_required_when_no_version_is_named(string? ifMatch)
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PutAsync(client, database, EditedSales, ifMatch);

        await ShouldRequireVersion(response);
        (await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken))
            .GetProperty("name").GetString().Should().Be("Sales (production)");
    }

    [Fact]
    public async Task EditDatabase_should_return_precondition_failed_when_another_change_lands_first()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);
        var id = Guid.Parse(database[(database.LastIndexOf('/') + 1)..]);

        using var response = await RaceAsync(
            (connection, transaction) => new NpgsqlCommand(
                """UPDATE inventory.databases SET "Name" = 'Sales (theirs)' WHERE "Id" = @id""",
                connection,
                transaction)
            {
                Parameters = { new("id", id) },
            },
            () => InventoryApi.PutAsync(client, database, EditedSales, read));

        await ShouldBeStale(response);
        (await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken))
            .GetProperty("name").GetString().Should().Be("Sales (theirs)");
    }

    [Fact]
    public async Task ChangeOwners_should_return_the_new_version_when_the_version_is_current()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);

        using var response = await InventoryApi.PutAsync(client, $"{database}/owners", NewOwners, read);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Body(response);
        body.GetProperty("users").EnumerateArray().Select(user => user.GetString()).Should().Equal("dave");
        Tag(body).Should().NotBe(read).And.Be(response.Headers.ETag!.Tag);
    }

    [Fact]
    public async Task ChangeOwners_should_return_precondition_failed_when_the_version_is_stale()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);
        (await InventoryApi.PutAsync(client, database, EditedSales, read)).EnsureSuccessStatusCode();

        using var response = await InventoryApi.PutAsync(client, $"{database}/owners", NewOwners, read);

        await ShouldBeStale(response);
        (await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken))
            .GetProperty("owners").GetProperty("users").EnumerateArray().Select(user => user.GetString())
            .Should().Equal("carol");
    }

    [Theory]
    // If-Match values that name no single version: absent, empty, any, unquoted, weak, a list.
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("731")]
    [InlineData("W/\"731\"")]
    [InlineData("\"731\", \"732\"")]
    public async Task ChangeOwners_should_return_precondition_required_when_no_version_is_named(string? ifMatch)
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PutAsync(client, $"{database}/owners", NewOwners, ifMatch);

        await ShouldRequireVersion(response);
    }

    [Fact]
    public async Task RetireDatabase_should_return_the_new_version_when_the_version_is_current()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);

        using var response = await InventoryApi.PostAsync(client, $"{database}/retire", read);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Body(response);
        body.GetProperty("retiredAt").GetDateTimeOffset().Should().Be(GrantApiFactory.Now);
        Tag(body).Should().NotBe(read).And.Be(response.Headers.ETag!.Tag);
    }

    [Fact]
    public async Task RetireDatabase_should_return_precondition_failed_when_the_version_is_stale()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var read = await InventoryApi.TagAsync(client, database);
        (await InventoryApi.PutAsync(client, $"{database}/owners", NewOwners, read)).EnsureSuccessStatusCode();

        using var response = await InventoryApi.PostAsync(client, $"{database}/retire", read);

        await ShouldBeStale(response);
        (await client.GetFromJsonAsync<JsonElement>(database, TestContext.Current.CancellationToken))
            .GetProperty("retiredAt").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    // If-Match values that name no single version: absent, empty, any, unquoted, weak, a list.
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("731")]
    [InlineData("W/\"731\"")]
    [InlineData("\"731\", \"732\"")]
    public async Task RetireDatabase_should_return_precondition_required_when_no_version_is_named(string? ifMatch)
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PostAsync(client, $"{database}/retire", ifMatch);

        await ShouldRequireVersion(response);
    }

    [Fact]
    public async Task Changes_should_chain_from_the_version_each_one_returns()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var edited = await InventoryApi.PutAsync(client, database, EditedSales, await InventoryApi.TagAsync(client, database));
        using var owned = await InventoryApi.PutAsync(client, $"{database}/owners", NewOwners, Tag(await Body(edited)));
        using var retired = await InventoryApi.PostAsync(client, $"{database}/retire", owned.Headers.ETag!.Tag);

        retired.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DefineEnvironment_should_return_the_version_when_environment_is_new()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        using var response = await InventoryApi.PutAsync(client, $"{Environments}/qa", new { kind = "non-production" }, ifMatch: null);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var saved = Tag(await Body(response));
        response.Headers.ETag!.Tag.Should().Be(saved);
        (await InventoryApi.EnvironmentTagAsync(client, "qa")).Should().Be(saved);
    }

    [Fact]
    public async Task DefineEnvironment_should_return_precondition_failed_when_a_version_is_named_for_a_new_environment()
    {
        using var client = api.CreateClient(Admin, AdminRole);

        using var response = await InventoryApi.PutAsync(client, $"{Environments}/qa", new { kind = "non-production" }, "\"731\"");

        await ShouldBeStale(response);
        (await InventoryApi.EnvironmentTagAsync(client, "qa")).Should().BeNull();
    }

    [Fact]
    public async Task DefineEnvironment_should_return_the_new_version_when_the_version_is_current()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var read = await InventoryApi.EnvironmentTagAsync(client, "staging");

        using var response = await InventoryApi.PutAsync(client, $"{Environments}/staging", new { kind = "production" }, read);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await Body(response);
        body.GetProperty("kind").GetString().Should().Be("production");
        Tag(body).Should().NotBe(read).And.Be(response.Headers.ETag!.Tag);
    }

    [Fact]
    public async Task DefineEnvironment_should_return_precondition_failed_when_the_version_is_stale()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var read = await InventoryApi.EnvironmentTagAsync(client, "staging");
        (await InventoryApi.PutAsync(client, $"{Environments}/staging", new { kind = "production" }, read)).EnsureSuccessStatusCode();

        using var response = await InventoryApi.PutAsync(client, $"{Environments}/staging", new { kind = "non-production" }, read);

        await ShouldBeStale(response);
        (await KindOf(client, "staging")).Should().Be("production");
    }

    [Theory]
    // If-Match values that name no single version: absent, empty, any, unquoted, weak, a list.
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("731")]
    [InlineData("W/\"731\"")]
    [InlineData("\"731\", \"732\"")]
    public async Task DefineEnvironment_should_return_precondition_required_when_environment_exists_and_no_version_is_named(string? ifMatch)
    {
        using var client = api.CreateClient(Admin, AdminRole);

        using var response = await InventoryApi.PutAsync(client, $"{Environments}/staging", new { kind = "production" }, ifMatch);

        await ShouldRequireVersion(response);
        (await KindOf(client, "staging")).Should().Be("non-production");
    }

    [Fact]
    public async Task DefineEnvironment_should_return_precondition_failed_when_another_reclassification_lands_first()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var read = await InventoryApi.EnvironmentTagAsync(client, "staging");

        using var response = await RaceAsync(
            (connection, transaction) => new NpgsqlCommand(
                """UPDATE inventory.environments SET "Kind" = 'NonProduction', "ModifiedBy" = 'erin' WHERE "Name" = 'staging'""",
                connection,
                transaction),
            () => InventoryApi.PutAsync(client, $"{Environments}/staging", new { kind = "production" }, read));

        await ShouldBeStale(response);
        (await KindOf(client, "staging")).Should().Be("non-production");
        (await InventoryApi.EnvironmentTagAsync(client, "staging")).Should().NotBe(read);
    }

    private static object Edit(string name)
        => new { name, environment = "production", hosting = "self-managed", host = "sales-db.internal.example", port = 5432, catalog = "sales", connectionSecret = "sales-production" };

    private static async Task<JsonElement> Body(HttpResponseMessage response)
        => await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private static string Tag(JsonElement resource) => $"\"{resource.GetProperty("version").GetString()}\"";

    private static async Task<string?> KindOf(HttpClient client, string environment)
        => (await client.GetFromJsonAsync<JsonElement>(Environments, TestContext.Current.CancellationToken))
            .EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == environment)
            .GetProperty("kind").GetString();

    private static async Task ShouldBeStale(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        (await Body(response)).GetProperty("title").GetString().Should().Be("Version out of date");
    }

    private static async Task ShouldRequireVersion(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be((HttpStatusCode)428);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        (await Body(response)).GetProperty("title").GetString().Should().Be("Version required");
    }

    /// <summary>
    /// Sends <paramref name="change"/> while another transaction holds the row it changes, changed
    /// but not committed: the handler reads the committed row, finds the version it was sent, and
    /// waits at save; the other transaction then commits, so the save meets a newer row than it read.
    /// </summary>
    private async Task<HttpResponseMessage> RaceAsync(
        Func<NpgsqlConnection, NpgsqlTransaction, NpgsqlCommand> otherChange,
        Func<Task<HttpResponseMessage>> change)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataSource = api.Services.GetRequiredService<NpgsqlDataSource>();
        await using var holder = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await holder.BeginTransactionAsync(cancellationToken);
        await using (var command = otherChange(holder, transaction))
        {
            (await command.ExecuteNonQueryAsync(cancellationToken)).Should().Be(1);
        }

        var pending = change();
        await WaitUntilBlockedByAsync(dataSource, holder.ProcessID, pending);
        await transaction.CommitAsync(cancellationToken);
        return await pending;
    }

    // PostgreSQL is the only witness that the change waits on the holder's row lock: poll it from
    // another connection, outside any transaction, since a transaction reads the activity only once.
    private static async Task WaitUntilBlockedByAsync(NpgsqlDataSource dataSource, int holder, Task pending)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var blocked = dataSource.CreateCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE @holder = ANY (pg_blocking_pids(pid)))");
        blocked.Parameters.AddWithValue("holder", holder);
        var elapsed = Stopwatch.StartNew();
        while (await blocked.ExecuteScalarAsync(cancellationToken) is not true)
        {
            pending.IsCompleted.Should().BeFalse("the change should wait for the other transaction at save");
            elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30), "the change should reach its save");
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        }
    }
}
