using System.Text.Json;
using Grant.Access.Domain;
using Grant.Access.Features.Notifications;
using Grant.Access.Persistence;
using Grant.IntegrationTests.Audit;
using Grant.IntegrationTests.Identity;
using Grant.IntegrationTests.Inventory;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Grant.IntegrationTests.Access.AccessApi;

namespace Grant.IntegrationTests.Access;

/// <summary>
/// The policy changes an inventory change causes: an environment reclassified, or a database moved
/// to an environment of another kind, announced as <c>policy.changed</c> to the people it concerns.
/// </summary>
public sealed class PolicyChangesFromInventoryTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string AdminSubject = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    // Sales (staging) is owned by carol, by name, and the sales-dba group (erin); bob has an open
    // request on it. Billing (staging), owned by dave, has a policy of its own.
    private const string Requester = "bob";
    private const string Owner = "carol";
    private const string GroupOwner = "erin";
    private const string OwnerGroup = "sales-dba";
    private const string OtherOwner = "dave";

    private const string BobEmail = "bob@example.test";
    private const string CarolEmail = "carol@example.test";
    private const string ErinEmail = "erin@example.test";

    private string _staging = "";
    private string _billing = "";

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        using var admin = Admin();
        await InventoryApi.DefineEnvironmentAsync(admin, "production", "production");
        await InventoryApi.DefineEnvironmentAsync(admin, "staging", "non-production");
        await InventoryApi.DefineEnvironmentAsync(admin, "qa", "non-production");
        _staging = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesStaging(payload =>
        {
            payload["owners"] = new { users = new[] { Owner }, groups = new[] { OwnerGroup } };
            payload["profiles"] = new[] { "read", "write" };
        }));
        _billing = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesStaging(payload =>
        {
            payload["name"] = "Billing (staging)";
            payload["catalog"] = "billing";
            payload["owners"] = new { users = new[] { OtherOwner }, groups = Array.Empty<string>() };
        }));
        await PeopleDirectory.RecordAsync(api, Requester, "Bob Martin", BobEmail);
        await PeopleDirectory.RecordAsync(api, Owner, "Carol Diaz", CarolEmail);
        await PeopleDirectory.RecordAsync(api, GroupOwner, "Erin Moss", ErinEmail, OwnerGroup);
        await PeopleDirectory.RecordAsync(api, OtherOwner, "Dave Lee", "dave@example.test");
        await PeopleDirectory.RecordAsync(api, AdminSubject, "Alice Admin", "alice@example.test");

        using var dave = As(OtherOwner);
        using var own = await PutAsync(dave, PolicyOf(_billing), new { approvals = 1, maxDuration = "02:00:00", autoApproval = (object?)null });
        own.EnsureSuccessStatusCode();
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _staging, profile: "write", duration: "01:00:00");
        using var policy = await PutAsync(admin, $"{Policies}/production", new { approvals = 2, maxDuration = "04:00:00", autoApproval = (object?)null });
        policy.EnsureSuccessStatusCode();
        await FlushAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ReclassifyEnvironment_should_email_the_owners_and_open_requesters_of_its_databases_that_follow_their_kind()
    {
        using var admin = Admin();

        await InventoryApi.DefineEnvironmentAsync(admin, "staging", "production");
        await api.RelayAsync();
        var result = await api.DispatchAsync();

        result.Expanded.Should().Be(1);
        // dave's Billing (staging) keeps its own policy: he hears of nothing.
        api.Smtp.Received.SelectMany(email => email.Recipients).Should().BeEquivalentTo(CarolEmail, ErinEmail, BobEmail);
        var email = api.Smtp.Received[0];
        email.Message.Subject.Should().Be("The approval policy of the databases in staging changed");
        email.Text.Should().Contain("Alice Admin reclassified the environment staging from non-production to production: its databases without a policy of their own follow the approval policy of production databases:")
            .And.Contain("- Approvals: 2 from different owners, never the requester")
            .And.Contain("- Longest duration: 4 hours")
            .And.Contain("- Approves alone: never")
            .And.Contain("Requests already submitted keep the policy that judged them.")
            .And.Contain($"{GrantApiFactory.BaseUrl}/policies");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Type.Should().Be("policy.changed");
        webhook.Data.GetProperty("cause").GetString().Should().Be("environment-reclassified");
        webhook.Data.GetProperty("scope").GetString().Should().Be("environment-kind");
        webhook.Data.GetProperty("environmentKind").GetString().Should().Be("production");
        webhook.Data.GetProperty("environment").GetProperty("name").GetString().Should().Be("staging");
        webhook.Data.GetProperty("environment").GetProperty("previousName").ValueKind.Should().Be(JsonValueKind.Null);
        webhook.Data.GetProperty("environment").GetProperty("previousKind").GetString().Should().Be("non-production");
        webhook.Data.GetProperty("database").ValueKind.Should().Be(JsonValueKind.Null);
        webhook.Data.GetProperty("policy").GetProperty("approvals").GetInt32().Should().Be(2);
        webhook.Data.GetProperty("actor").GetProperty("subject").GetString().Should().Be(AdminSubject);
    }

    [Fact]
    public async Task ReclassifyEnvironment_should_announce_nothing_when_each_of_its_databases_has_its_own_policy()
    {
        using var admin = Admin();
        using var carol = As(Owner);
        using var own = await PutAsync(carol, PolicyOf(_staging), new { approvals = 1, maxDuration = "02:00:00", autoApproval = (object?)null });
        own.EnsureSuccessStatusCode();
        await FlushAsync();

        await InventoryApi.DefineEnvironmentAsync(admin, "staging", "production");
        await api.RelayAsync();
        var result = await api.DispatchAsync();

        result.Should().Be(new DispatchResult(Expanded: 0, Sent: 0, Failed: 0));
        api.Smtp.Received.Should().BeEmpty();
        api.Webhooks.Received.Should().BeEmpty();
        (await ProcessedEventTypesAsync()).Should().Equal("inventory.environment.reclassified");
    }

    [Fact]
    public async Task EditDatabase_should_email_the_owners_and_open_requesters_when_a_database_moves_to_an_environment_of_another_kind()
    {
        using var admin = Admin();

        await MoveAsync(admin, _staging, "production");
        await api.RelayAsync();
        var result = await api.DispatchAsync();

        result.Expanded.Should().Be(1);
        api.Smtp.Received.SelectMany(email => email.Recipients).Should().BeEquivalentTo(CarolEmail, ErinEmail, BobEmail);
        var email = api.Smtp.Received[0];
        email.Message.Subject.Should().Be("The approval policy of Sales (staging) changed");
        email.Text.Should().Contain("Alice Admin moved Sales (staging) from the environment staging (non-production) to production (production): without a policy of its own, it follows the approval policy of production databases:")
            .And.Contain("- Approvals: 2 from different owners, never the requester")
            .And.Contain($"{GrantApiFactory.BaseUrl}/databases/{IdOf(_staging)}");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Type.Should().Be("policy.changed");
        webhook.Data.GetProperty("cause").GetString().Should().Be("database-moved");
        webhook.Data.GetProperty("scope").GetString().Should().Be("environment-kind");
        webhook.Data.GetProperty("environmentKind").GetString().Should().Be("production");
        webhook.Data.GetProperty("database").GetProperty("id").GetString().Should().Be(IdOf(_staging));
        webhook.Data.GetProperty("environment").GetProperty("name").GetString().Should().Be("production");
        webhook.Data.GetProperty("environment").GetProperty("previousName").GetString().Should().Be("staging");
        webhook.Data.GetProperty("environment").GetProperty("previousKind").GetString().Should().Be("non-production");
        webhook.Data.GetProperty("policy").GetProperty("maxDuration").GetString().Should().Be("04:00:00");
    }

    [Fact]
    public async Task EditDatabase_should_announce_nothing_when_the_database_moves_to_an_environment_of_the_same_kind_or_has_its_own_policy()
    {
        using var admin = Admin();

        await MoveAsync(admin, _staging, "qa");
        await MoveAsync(admin, _billing, "production");
        await api.RelayAsync();
        var result = await api.DispatchAsync();

        result.Should().Be(new DispatchResult(Expanded: 0, Sent: 0, Failed: 0));
        api.Smtp.Received.Should().BeEmpty();
        api.Webhooks.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task RelayAsync_should_announce_an_inventory_change_once_when_its_event_is_delivered_again()
    {
        using var admin = Admin();
        await InventoryApi.DefineEnvironmentAsync(admin, "staging", "production");
        // Relayed in between: Access reads the environment's databases as they are when it hears of it.
        await api.RelayAsync();
        await MoveAsync(admin, _staging, "qa");
        await api.RelayAsync();
        await api.DispatchAsync();
        var notifications = await NotificationIdsAsync();
        api.Smtp.Reset();
        api.Webhooks.Reset();

        // The relay hands the same events over again, as after a replica stopped before marking them.
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Set<OutboxMessage>()
                .ExecuteUpdateAsync(update => update.SetProperty(message => message.RelayedAt, (DateTimeOffset?)null), Cancellation);
        }

        await api.RelayAsync();
        var result = await api.DispatchAsync();

        notifications.Should().HaveCount(2);
        (await NotificationIdsAsync()).Should().BeEquivalentTo(notifications);
        result.Should().Be(new DispatchResult(Expanded: 0, Sent: 0, Failed: 0));
        api.Smtp.Received.Should().BeEmpty();
        api.Webhooks.Received.Should().BeEmpty();
        (await ProcessedEventTypesAsync()).Should().BeEquivalentTo("inventory.environment.reclassified", "inventory.database.moved");
    }

    private HttpClient Admin() => api.Client(AdminSubject, roles: AdminRole);

    private HttpClient As(string subject) => api.Client(subject);

    /// <summary>Moves <paramref name="database"/>, a Sales (staging)-like entry, to <paramref name="environment"/>, all else unchanged.</summary>
    private static async Task MoveAsync(HttpClient admin, string database, string environment)
    {
        var current = await ReadAsync(admin, database);
        using var response = await InventoryApi.PutAsync(
            admin,
            database,
            new
            {
                name = current.GetProperty("name").GetString(),
                environment,
                hosting = current.GetProperty("hosting").GetString(),
                host = current.GetProperty("host").GetString(),
                port = current.GetProperty("port").GetInt32(),
                catalog = current.GetProperty("catalog").GetString(),
                connectionSecret = (string?)null,
            },
            await InventoryApi.TagAsync(admin, database));
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Relays the outboxes and sends what the notification outbox holds, then forgets what the fake servers received.</summary>
    private async Task FlushAsync()
    {
        await api.RelayAsync();
        await api.DispatchAsync();
        api.Smtp.Reset();
        api.Webhooks.Reset();
    }

    /// <summary>The notifications of the policy changes the inventory caused.</summary>
    private async Task<IReadOnlyList<Guid>> NotificationIdsAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccessDbContext>().Notifications.AsNoTracking()
            .Where(notification => notification.Cause == PolicyChangeCause.EnvironmentReclassified || notification.Cause == PolicyChangeCause.DatabaseMoved)
            .Select(notification => notification.Id)
            .ToListAsync(Cancellation);
    }

    private async Task<IReadOnlyList<string>> ProcessedEventTypesAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccessDbContext>().ProcessedEvents.AsNoTracking()
            .Select(processed => processed.Type)
            .ToListAsync(Cancellation);
    }
}
