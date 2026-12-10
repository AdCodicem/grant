using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.IntegrationTests.Audit;
using Grant.SharedKernel.Auditing;

namespace Grant.IntegrationTests.Inventory;

public sealed class InventoryAuditTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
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
    public async Task DefineEnvironment_should_record_environment_defined()
    {
        var records = await api.AuditRecordsAsync("inventory.environment.defined");

        records.Should().HaveCount(2);
        var record = records.Single(defined => AuditApi.TargetsOf(defined).Contains("environment:staging"));

        ShouldBeAChangeBy(Admin, record);
        AuditApi.TargetsOf(record).Should().Equal("environment:staging");
        var details = AuditApi.DetailsOf(record);
        ((string?)details["name"]).Should().Be("staging");
        ((string?)details["kind"]).Should().Be("non-production");
        record.OccurredAt.Should().Be(GrantApiFactory.Now);
    }

    [Fact]
    public async Task DefineEnvironment_should_record_environment_reclassified_with_both_kinds()
    {
        using var client = api.CreateClient("bob", AdminRole);
        await InventoryApi.DefineEnvironmentAsync(client, "staging", "production");

        var record = await api.SingleAuditRecordAsync("inventory.environment.reclassified");

        ShouldBeAChangeBy("bob", record);
        AuditApi.TargetsOf(record).Should().Equal("environment:staging");
        var details = AuditApi.DetailsOf(record);
        ((string?)details["name"]).Should().Be("staging");
        ((string?)details["previousKind"]).Should().Be("non-production");
        ((string?)details["kind"]).Should().Be("production");
    }

    [Fact]
    public async Task RegisterDatabase_should_record_database_registered_without_a_secret()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        var record = await api.SingleAuditRecordAsync("inventory.database.registered");

        ShouldBeAChangeBy(Admin, record);
        AuditApi.TargetsOf(record).Should().Equal($"database:{IdOf(database)}", "environment:production");
        var details = AuditApi.DetailsOf(record);
        ((string?)details["databaseId"]).Should().Be(IdOf(database));
        ((string?)details["name"]).Should().Be("Sales (production)");
        ((string?)details["engine"]).Should().Be("postgresql");
        ((string?)details["environment"]).Should().Be("production");
        ((string?)details["environmentKind"]).Should().Be("production");
        ((string?)details["host"]).Should().Be("sales-db.internal.example");
        ((int?)details["port"]).Should().Be(5432);
        ((string?)details["connectionSecret"]).Should().Be("sales-production");
        Strings(details["ownerUsers"]).Should().Equal("carol");
        Strings(details["ownerGroups"]).Should().Equal("sales-dba");
        Strings(details["profiles"]).Should().Equal("read", "write");
        record.Details.Should().NotContainAny("password", "Password");
    }

    [Fact]
    public async Task EditDatabase_should_record_each_changed_field_and_the_move()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PutAsync(
            client,
            database,
            new { name = "Sales (EU)", environment = "staging", hosting = "self-managed", host = "sales-db.internal.example", port = 5433, catalog = "sales", connectionSecret = (string?)null },
            await InventoryApi.TagAsync(client, database));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var edited = await api.SingleAuditRecordAsync("inventory.database.edited");
        ShouldBeAChangeBy(Admin, edited);
        AuditApi.TargetsOf(edited).Should().Equal($"database:{IdOf(database)}", "environment:production", "environment:staging");
        var details = AuditApi.DetailsOf(edited);
        ((string?)details["environment"]).Should().Be("staging");
        ((string?)details["previousEnvironment"]).Should().Be("production");
        ((string?)details["name"]!["previous"]).Should().Be("Sales (production)");
        ((string?)details["name"]!["current"]).Should().Be("Sales (EU)");
        ((int?)details["port"]!["previous"]).Should().Be(5432);
        ((int?)details["port"]!["current"]).Should().Be(5433);
        ((string?)details["connectionSecret"]!["previous"]).Should().Be("sales-production");
        details["connectionSecret"]!["current"].Should().BeNull();
        details.ContainsKey("host").Should().BeFalse();
        details.ContainsKey("hosting").Should().BeFalse();
        details.ContainsKey("catalog").Should().BeFalse();

        var moved = await api.SingleAuditRecordAsync("inventory.database.moved");
        ShouldBeAChangeBy(Admin, moved);
        AuditApi.TargetsOf(moved).Should().Equal($"database:{IdOf(database)}", "environment:production", "environment:staging");
        var move = AuditApi.DetailsOf(moved);
        ((string?)move["databaseId"]).Should().Be(IdOf(database));
        ((string?)move["previousEnvironment"]).Should().Be("production");
        ((string?)move["previousKind"]).Should().Be("production");
        ((string?)move["environment"]).Should().Be("staging");
        ((string?)move["kind"]).Should().Be("non-production");
    }

    [Fact]
    public async Task EditDatabase_should_record_no_move_when_the_environment_stays()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PutAsync(
            client,
            database,
            new { name = "Sales", environment = "production", hosting = "self-managed", host = "sales-db.internal.example", port = 5432, catalog = "sales", connectionSecret = "sales-production" },
            await InventoryApi.TagAsync(client, database));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var details = AuditApi.DetailsOf(await api.SingleAuditRecordAsync("inventory.database.edited"));
        details.ContainsKey("previousEnvironment").Should().BeFalse();
        ((string?)details["name"]!["current"]).Should().Be("Sales");
        (await api.AuditRecordsAsync("inventory.database.moved")).Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeOwners_should_record_the_previous_and_new_owners()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PutAsync(
            client,
            $"{database}/owners",
            new { users = new[] { "dave" }, groups = new[] { "sales-dba" } },
            await InventoryApi.TagAsync(client, database));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("inventory.database.owners-changed");
        ShouldBeAChangeBy(Admin, record);
        AuditApi.TargetsOf(record).Should().Equal($"database:{IdOf(database)}", "environment:production");
        var details = AuditApi.DetailsOf(record);
        Strings(details["previousOwnerUsers"]).Should().Equal("carol");
        Strings(details["previousOwnerGroups"]).Should().Equal("sales-dba");
        Strings(details["ownerUsers"]).Should().Equal("dave");
        Strings(details["ownerGroups"]).Should().Equal("sales-dba");
    }

    [Fact]
    public async Task ChangeProfiles_should_record_the_previous_and_new_profiles()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());

        using var response = await InventoryApi.PutAsync(
            client,
            $"{database}/profiles",
            new { profiles = new[] { "admin" } },
            await InventoryApi.TagAsync(client, database));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("inventory.database.profiles-changed");
        ShouldBeAChangeBy(Admin, record);
        AuditApi.TargetsOf(record).Should().Equal($"database:{IdOf(database)}", "environment:production");
        var details = AuditApi.DetailsOf(record);
        Strings(details["previousProfiles"]).Should().Equal("read", "write");
        Strings(details["profiles"]).Should().Equal("admin");
    }

    [Fact]
    public async Task RetireDatabase_should_record_database_retired()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        api.Clock.Advance(TimeSpan.FromMinutes(5));

        await InventoryApi.RetireAsync(client, database);

        var record = await api.SingleAuditRecordAsync("inventory.database.retired");
        ShouldBeAChangeBy(Admin, record);
        AuditApi.TargetsOf(record).Should().Equal($"database:{IdOf(database)}", "environment:production");
        var details = AuditApi.DetailsOf(record);
        ((string?)details["databaseId"]).Should().Be(IdOf(database));
        ((string?)details["name"]).Should().Be("Sales (production)");
        record.OccurredAt.Should().Be(GrantApiFactory.Now.AddMinutes(5));
    }

    [Fact]
    public async Task CheckConnection_should_record_a_failed_privileged_use_with_the_failure()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction(payload => payload["connectionSecret"] = "not-in-configuration"));

        using var response = await client.PostAsync($"{database}/connection-check", content: null, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("inventory.database.connection-checked");
        record.Actor.Value.Should().Be(Admin);
        record.Category.Should().Be(AuditCategory.Privileged);
        record.Outcome.Should().Be(AuditOutcome.Failed);
        AuditApi.TargetsOf(record).Should().Equal($"database:{IdOf(database)}");
        record.TraceId.Should().NotBeNullOrEmpty();
        var details = AuditApi.DetailsOf(record);
        ((string?)details["result"]).Should().Be("secret-missing");
        ((string?)details["connectionSecret"]).Should().Be("not-in-configuration");
        ((string?)details["host"]).Should().Be("sales-db.internal.example");
        ((int?)details["port"]).Should().Be(5432);
        ((string?)details["engine"]).Should().Be("postgresql");
    }

    [Fact]
    public async Task A_refused_change_should_record_nothing()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        var current = await InventoryApi.TagAsync(client, database);
        var before = await api.AuditRecordsAsync();

        using var duplicate = await client.PostAsync(InventoryApi.Databases, JsonContent.Create(InventoryApi.SalesProduction()), TestContext.Current.CancellationToken);
        using var undefined = await InventoryApi.PutAsync(
            client,
            database,
            new { name = "Sales", environment = "qa", hosting = "self-managed", host = "sales-db", port = 5432, catalog = "sales", connectionSecret = (string?)null },
            current);
        using var stale = await InventoryApi.PutAsync(client, $"{database}/owners", new { users = new[] { "dave" }, groups = Array.Empty<string>() }, "\"0\"");
        using var noVersion = await InventoryApi.PutAsync(client, $"{InventoryApi.Environments}/staging", new { kind = "production" }, ifMatch: null);
        using var noProfile = await InventoryApi.PutAsync(client, $"{database}/profiles", new { profiles = Array.Empty<string>() }, current);

        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        undefined.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        noVersion.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        noProfile.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await api.AuditRecordsAsync()).Where(IsNotARead).Select(record => record.EventId).Should().Equal(before.Where(IsNotARead).Select(record => record.EventId));
    }

    [Fact]
    public async Task A_change_to_a_retired_database_should_record_nothing()
    {
        using var client = api.CreateClient(Admin, AdminRole);
        var database = await InventoryApi.RegisterAsync(client, InventoryApi.SalesProduction());
        await InventoryApi.RetireAsync(client, database);
        var before = await api.AuditRecordsAsync();

        using var owners = await InventoryApi.PutAsync(client, $"{database}/owners", new { users = new[] { "dave" }, groups = Array.Empty<string>() }, await InventoryApi.TagAsync(client, database));
        using var retire = await InventoryApi.PostAsync(client, $"{database}/retire", await InventoryApi.TagAsync(client, database));
        using var check = await client.PostAsync($"{database}/connection-check", content: null, TestContext.Current.CancellationToken);

        owners.StatusCode.Should().Be(HttpStatusCode.Conflict);
        retire.StatusCode.Should().Be(HttpStatusCode.Conflict);
        check.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await api.AuditRecordsAsync()).Where(IsNotARead).Select(record => record.EventId).Should().Equal(before.Where(IsNotARead).Select(record => record.EventId));
    }

    // The tag reads (GET) are recorded at the Reads level; only changes matter here.
    private static bool IsNotARead(AuditRecord record) => record.Category != AuditCategory.Read;

    private static void ShouldBeAChangeBy(string actor, AuditRecord record)
    {
        record.Actor.Value.Should().Be(actor);
        record.Category.Should().Be(AuditCategory.Change);
        record.Outcome.Should().Be(AuditOutcome.Succeeded);
        record.Reason.Should().BeNull();
    }

    private static string IdOf(string database) => database[(database.LastIndexOf('/') + 1)..];

    private static IEnumerable<string?> Strings(JsonNode? node) => node!.AsArray().Select(item => (string?)item);
}
