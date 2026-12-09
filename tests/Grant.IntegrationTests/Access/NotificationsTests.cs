using System.Globalization;
using System.Net;
using System.Text.Json;
using Grant.Access.Domain;
using Grant.Access.Features.Notifications;
using Grant.Access.Persistence;
using Grant.IntegrationTests.Identity;
using Grant.IntegrationTests.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Grant.IntegrationTests.Access.AccessApi;

namespace Grant.IntegrationTests.Access;

public sealed class NotificationsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string AdminSubject = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    // Sales (production) and Sales (staging) are owned by carol, by name, and the sales-dba group;
    // they offer read and write. bob requests, erin is in sales-dba, dave owns Billing (production).
    private const string Requester = "bob";
    private const string Owner = "carol";
    private const string GroupOwner = "erin";
    private const string OwnerGroup = "sales-dba";
    private const string OtherOwner = "dave";

    private const string BobEmail = "bob@example.test";
    private const string CarolEmail = "carol@example.test";
    private const string ErinEmail = "erin@example.test";
    private const string DaveEmail = "dave@example.test";

    private string _production = "";
    private string _staging = "";

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        using var admin = Admin();
        await InventoryApi.DefineEnvironmentAsync(admin, "production", "production");
        await InventoryApi.DefineEnvironmentAsync(admin, "staging", "non-production");
        _production = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
        _staging = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesStaging(payload =>
        {
            payload["owners"] = new { users = new[] { Owner }, groups = new[] { OwnerGroup } };
            payload["profiles"] = new[] { "read", "write" };
        }));
        await PeopleDirectory.RecordAsync(api, Requester, "Bob Martin", BobEmail);
        await PeopleDirectory.RecordAsync(api, Owner, "Carol Diaz", CarolEmail);
        await PeopleDirectory.RecordAsync(api, GroupOwner, "Erin Moss", ErinEmail, OwnerGroup);
        await PeopleDirectory.RecordAsync(api, OtherOwner, "Dave Lee", DaveEmail);
        await PeopleDirectory.RecordAsync(api, AdminSubject, "Alice Admin", "alice@example.test");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task DispatchNotifications_should_email_the_owners_and_post_a_signed_webhook_when_a_request_waits_for_approval()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _production);

        var result = await api.DispatchAsync();

        result.Should().Be(new DispatchResult(Expanded: 1, Sent: 3, Failed: 0));
        api.Smtp.Received.SelectMany(email => email.Recipients).Should().BeEquivalentTo(CarolEmail, ErinEmail);
        var email = api.Smtp.Received[0];
        email.From.Should().Be("grant@example.test");
        email.Message.Subject.Should().Be("Bob Martin asks for write access to Sales (production)");
        email.Text.Should().Contain("for 4 hours, from its approval.")
            .And.Contain("Reason: Investigate INC-4211")
            .And.Contain($"{GrantApiFactory.BaseUrl}{RequestPath(route)}");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Url.Should().Be(new Uri(GrantApiFactory.WebhookUrl));
        webhook.MediaType.Should().Be("application/json");
        webhook.Id.Should().StartWith("msg_");
        webhook.Timestamp.Should().Be(GrantApiFactory.Now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        api.Webhooks.IsSigned(webhook).Should().BeTrue();
        webhook.Type.Should().Be("request.submitted");
        var request = webhook.Data.GetProperty("request");
        request.GetProperty("id").GetString().Should().Be(IdOf(route));
        request.GetProperty("database").GetProperty("id").GetString().Should().Be(IdOf(_production));
        request.GetProperty("database").GetProperty("name").GetString().Should().Be("Sales (production)");
        request.GetProperty("database").GetProperty("environmentKind").GetString().Should().Be("production");
        request.GetProperty("requester").GetProperty("subject").GetString().Should().Be(Requester);
        request.GetProperty("requester").GetProperty("name").GetString().Should().Be("Bob Martin");
        request.GetProperty("profile").GetString().Should().Be("write");
        request.GetProperty("duration").GetString().Should().Be("04:00:00");
        request.GetProperty("reason").GetString().Should().Be("Investigate INC-4211");
        request.GetProperty("start").ValueKind.Should().Be(JsonValueKind.Null);
        request.GetProperty("grant").ValueKind.Should().Be(JsonValueKind.Null);
        request.GetProperty("url").GetString().Should().Be($"{GrantApiFactory.BaseUrl}{RequestPath(route)}");
        webhook.Data.GetProperty("actor").GetProperty("subject").GetString().Should().Be(Requester);
        webhook.Data.GetProperty("comment").ValueKind.Should().Be(JsonValueKind.Null);
        webhook.Body.Should().Contain("\"timestamp\":\"2026-11-30T09:00:00+00:00\"");
    }

    [Fact]
    public async Task DispatchNotifications_should_never_log_the_webhook_url_when_it_posts_a_message()
    {
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _production);

        await api.DispatchAsync();

        api.Webhooks.Accepted.Should().ContainSingle();
        CapturedLogs.Shared.Events.Should().NotContain(logEvent => logEvent.Contains(GrantApiFactory.WebhookUrl, StringComparison.Ordinal));
    }

    [Fact]
    public async Task DispatchNotifications_should_email_the_requester_alone_when_the_policy_approves_at_once()
    {
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        var result = await api.DispatchAsync();

        result.Should().Be(new DispatchResult(Expanded: 1, Sent: 2, Failed: 0));
        var email = api.Smtp.Received.Should().ContainSingle().Subject;
        email.Recipients.Should().Equal(BobEmail);
        email.Message.Subject.Should().Be("Your read access to Sales (staging) is approved");
        email.Text.Should().Contain("The approval policy of Sales (staging) approved your request for read access to Sales (staging).")
            .And.Contain("It lasts from 2026-11-30 09:00 UTC to 2026-11-30 10:00 UTC.");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Type.Should().Be("request.approved");
        webhook.Data.GetProperty("actor").ValueKind.Should().Be(JsonValueKind.Null);
        var grant = webhook.Data.GetProperty("request").GetProperty("grant");
        grant.GetProperty("start").GetDateTimeOffset().Should().Be(GrantApiFactory.Now);
        grant.GetProperty("end").GetDateTimeOffset().Should().Be(GrantApiFactory.Now.AddHours(1));
    }

    [Fact]
    public async Task DispatchNotifications_should_announce_only_the_last_approval_when_a_policy_asks_two()
    {
        using var admin = Admin();
        using var bob = As(Requester);
        using var carol = As(Owner);
        using var erin = As(GroupOwner, OwnerGroup);
        using var policy = await PutAsync(admin, $"{Policies}/production", new { approvals = 2, maxDuration = "08:00:00", autoApproval = (object?)null });
        policy.EnsureSuccessStatusCode();
        var route = await SubmitOkAsync(bob, _production);
        await FlushAsync();

        using var first = await ActAsync(carol, route, "approve");
        first.EnsureSuccessStatusCode();
        var afterFirst = await api.DispatchAsync();
        using var second = await ActAsync(erin, route, "approve", new { comment = "For INC-4211 only." });
        second.EnsureSuccessStatusCode();
        var afterSecond = await api.DispatchAsync();

        afterFirst.Should().Be(new DispatchResult(Expanded: 0, Sent: 0, Failed: 0));
        afterSecond.Should().Be(new DispatchResult(Expanded: 1, Sent: 2, Failed: 0));
        var email = api.Smtp.Received.Should().ContainSingle().Subject;
        email.Recipients.Should().Equal(BobEmail);
        email.Message.Subject.Should().Be("Your write access to Sales (production) is approved");
        email.Text.Should().Contain("Erin Moss approved your request for write access to Sales (production).")
            .And.Contain("Comment: For INC-4211 only.");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Type.Should().Be("request.approved");
        webhook.Data.GetProperty("actor").GetProperty("subject").GetString().Should().Be(GroupOwner);
        webhook.Data.GetProperty("comment").GetString().Should().Be("For INC-4211 only.");
    }

    [Fact]
    public async Task DispatchNotifications_should_email_the_requester_when_an_owner_refuses()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _staging, profile: "write", duration: "01:00:00");
        await FlushAsync();

        using var refused = await ActAsync(carol, route, "refuse", new { comment = "Use the read replica." });
        refused.EnsureSuccessStatusCode();
        await api.DispatchAsync();

        var email = api.Smtp.Received.Should().ContainSingle().Subject;
        email.Recipients.Should().Equal(BobEmail);
        email.Message.Subject.Should().Be("Your request for write access to Sales (staging) was refused");
        email.Text.Should().Contain("Carol Diaz refused your request for write access to Sales (staging).")
            .And.Contain("Comment: Use the read replica.");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Type.Should().Be("request.refused");
        webhook.Data.GetProperty("comment").GetString().Should().Be("Use the read replica.");
    }

    [Fact]
    public async Task DispatchNotifications_should_only_post_the_webhook_when_a_request_is_cancelled_or_a_grant_relinquished()
    {
        using var bob = As(Requester);
        var pending = await SubmitOkAsync(bob, _production);
        var granted = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");
        await FlushAsync();

        using var cancelled = await ActAsync(bob, pending, "cancel");
        cancelled.EnsureSuccessStatusCode();
        using var relinquished = await ActAsync(bob, granted, "relinquish");
        relinquished.EnsureSuccessStatusCode();
        var result = await api.DispatchAsync();

        result.Should().Be(new DispatchResult(Expanded: 2, Sent: 2, Failed: 0));
        api.Smtp.Received.Should().BeEmpty();
        api.Webhooks.Accepted.Select(webhook => webhook.Type).Should().BeEquivalentTo("request.cancelled", "grant.relinquished");
    }

    [Fact]
    public async Task DispatchNotifications_should_email_the_requester_when_a_request_lapses_or_a_grant_expires()
    {
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _production);
        await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");
        await FlushAsync();

        api.Clock.Advance(TimeSpan.FromHours(25));
        (await api.SweepAsync()).Should().Be(new Grant.Access.Features.SweepRequests.SweepResult(Lapsed: 1, Expired: 1));
        await api.DispatchAsync();

        api.Smtp.Received.Should().HaveCount(2).And.OnlyContain(email => email.Recipients.SequenceEqual(new[] { BobEmail }));
        api.Smtp.Received.Select(email => email.Message.Subject).Should().BeEquivalentTo(
            "Your request for write access to Sales (production) lapsed",
            "Your read access to Sales (staging) expired");
        api.Smtp.Received.Single(email => email.Message.Subject!.EndsWith("expired", StringComparison.Ordinal)).Text
            .Should().Contain("Your read access to Sales (staging) ended on 2026-11-30 10:00 UTC.");
        api.Webhooks.Accepted.Select(webhook => webhook.Type).Should().BeEquivalentTo("request.lapsed", "grant.expired");
        api.Webhooks.Accepted.Should().OnlyContain(webhook => webhook.Data.GetProperty("actor").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task DispatchNotifications_should_email_the_requester_with_the_reason_when_an_owner_revokes_a_grant()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        using var erin = As(GroupOwner, OwnerGroup);
        var route = await SubmitOkAsync(bob, _production);
        using var approved = await ActAsync(carol, route, "approve");
        approved.EnsureSuccessStatusCode();
        await FlushAsync();

        using var revoked = await ActAsync(erin, route, "revoke", new { reason = "Left the sales team." });
        revoked.EnsureSuccessStatusCode();
        await api.DispatchAsync();

        var email = api.Smtp.Received.Should().ContainSingle().Subject;
        email.Recipients.Should().Equal(BobEmail);
        email.Message.Subject.Should().Be("Your write access to Sales (production) was revoked");
        email.Text.Should().Contain("Erin Moss revoked your write access to Sales (production) on 2026-11-30 09:00 UTC.")
            .And.Contain("Reason: Left the sales team.");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Type.Should().Be("grant.revoked");
        webhook.Data.GetProperty("comment").GetString().Should().Be("Left the sales team.");
    }

    [Fact]
    public async Task DispatchNotifications_should_email_the_owners_and_the_open_requesters_of_a_kind_when_its_policy_changes()
    {
        using var admin = Admin();
        using var bob = As(Requester);
        using var dave = As(OtherOwner);
        // Billing (production) has a policy of its own: its owner does not hear of the kind's.
        var billing = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction(payload =>
        {
            payload["name"] = "Billing (production)";
            payload["catalog"] = "billing";
            payload["owners"] = new { users = new[] { OtherOwner }, groups = Array.Empty<string>() };
        }));
        using var own = await PutAsync(dave, PolicyOf(billing), new { approvals = 1, maxDuration = "02:00:00", autoApproval = (object?)null });
        own.EnsureSuccessStatusCode();
        await SubmitOkAsync(bob, _production);
        await FlushAsync();

        using var changed = await PutAsync(admin, $"{Policies}/production", new { approvals = 2, maxDuration = "08:00:00", autoApproval = (object?)null });
        changed.EnsureSuccessStatusCode();
        await api.DispatchAsync();

        api.Smtp.Received.SelectMany(email => email.Recipients).Should().BeEquivalentTo(CarolEmail, ErinEmail, BobEmail);
        var email = api.Smtp.Received[0];
        email.Message.Subject.Should().Be("The approval policy of production databases changed");
        email.Text.Should().Contain("Alice Admin changed the approval policy of production databases, for those without a policy of their own:")
            .And.Contain("- Approvals: 2 from different owners, never the requester")
            .And.Contain("- Longest duration: 8 hours")
            .And.Contain("- Approves alone: never")
            .And.Contain("Requests already submitted keep the policy that judged them.")
            .And.Contain($"{GrantApiFactory.BaseUrl}/policies");
        var webhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        webhook.Type.Should().Be("policy.changed");
        webhook.Data.GetProperty("scope").GetString().Should().Be("environment-kind");
        webhook.Data.GetProperty("environmentKind").GetString().Should().Be("production");
        webhook.Data.GetProperty("database").ValueKind.Should().Be(JsonValueKind.Null);
        webhook.Data.GetProperty("policy").GetProperty("approvals").GetInt32().Should().Be(2);
        webhook.Data.GetProperty("policy").GetProperty("maxDuration").GetString().Should().Be("08:00:00");
        webhook.Data.GetProperty("actor").GetProperty("subject").GetString().Should().Be(AdminSubject);
    }

    [Fact]
    public async Task DispatchNotifications_should_email_the_other_owners_and_the_open_requesters_when_a_database_policy_is_given_and_removed()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        await SubmitOkAsync(bob, _production);
        await FlushAsync();

        using var given = await PutAsync(carol, PolicyOf(_production), new { approvals = 1, maxDuration = "02:00:00", autoApproval = new { upTo = "read", maxDuration = "01:00:00" } });
        given.EnsureSuccessStatusCode();
        await api.DispatchAsync();
        var givenEmails = api.Smtp.Received;
        var givenWebhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        api.Smtp.Reset();
        api.Webhooks.Reset();
        using var removed = await DeleteAsync(carol, PolicyOf(_production), (await BodyAsync(given)).GetProperty("version").GetString());
        removed.EnsureSuccessStatusCode();
        await api.DispatchAsync();

        givenEmails.SelectMany(email => email.Recipients).Should().BeEquivalentTo(ErinEmail, BobEmail);
        givenEmails[0].Message.Subject.Should().Be("The approval policy of Sales (production) changed");
        givenEmails[0].Text.Should().Contain("Carol Diaz gave Sales (production) its own approval policy:")
            .And.Contain("- Approves alone: read access for up to 1 hour")
            .And.Contain($"{GrantApiFactory.BaseUrl}/databases/{IdOf(_production)}");
        givenWebhook.Data.GetProperty("scope").GetString().Should().Be("database");
        givenWebhook.Data.GetProperty("database").GetProperty("name").GetString().Should().Be("Sales (production)");
        givenWebhook.Data.GetProperty("policy").GetProperty("autoApproval").GetProperty("upTo").GetString().Should().Be("read");
        api.Smtp.Received.SelectMany(email => email.Recipients).Should().BeEquivalentTo(ErinEmail, BobEmail);
        api.Smtp.Received[0].Message.Subject.Should().Be("Sales (production) follows the approval policy of production databases again");
        var removedWebhook = api.Webhooks.Accepted.Should().ContainSingle().Subject;
        removedWebhook.Type.Should().Be("policy.changed");
        removedWebhook.Data.GetProperty("policy").ValueKind.Should().Be(JsonValueKind.Null);
        removedWebhook.Data.GetProperty("environmentKind").GetString().Should().Be("production");
    }

    [Fact]
    public async Task DispatchNotifications_should_email_no_one_it_has_no_address_for()
    {
        using var admin = Admin();
        using var bob = As(Requester);
        var unknownOwner = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction(payload =>
        {
            payload["name"] = "Ledger (production)";
            payload["catalog"] = "ledger";
            payload["owners"] = new { users = new[] { "frank" }, groups = new[] { "ledger-dba" } };
        }));
        await SubmitOkAsync(bob, unknownOwner);

        var result = await api.DispatchAsync();

        result.Should().Be(new DispatchResult(Expanded: 1, Sent: 1, Failed: 0));
        api.Smtp.Received.Should().BeEmpty();
        api.Webhooks.Accepted.Should().ContainSingle().Which.Type.Should().Be("request.submitted");
    }

    [Fact]
    public async Task DispatchNotifications_should_retry_a_failed_webhook_later_with_the_same_message_identifier()
    {
        using var bob = As(Requester);
        api.Webhooks.FailNext(HttpStatusCode.InternalServerError);
        await SubmitOkAsync(bob, _production);

        var first = await api.DispatchAsync();
        var tooSoon = await api.DispatchAsync();
        api.Clock.Advance(Delivery.BackoffAfter(1));
        var retried = await api.DispatchAsync();

        first.Should().Be(new DispatchResult(Expanded: 1, Sent: 2, Failed: 1));
        tooSoon.Should().Be(new DispatchResult(Expanded: 0, Sent: 0, Failed: 0));
        retried.Should().Be(new DispatchResult(Expanded: 0, Sent: 1, Failed: 0));
        api.Webhooks.Received.Should().HaveCount(2);
        api.Webhooks.Received[0].Status.Should().Be(HttpStatusCode.InternalServerError);
        api.Webhooks.Received[1].Id.Should().Be(api.Webhooks.Received[0].Id);
        api.Webhooks.Received[1].Body.Should().Be(api.Webhooks.Received[0].Body);
        api.Webhooks.Received[1].Timestamp.Should().Be(GrantApiFactory.Now.AddSeconds(30).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        api.Webhooks.Received.Should().OnlyContain(webhook => api.Webhooks.IsSigned(webhook));
    }

    [Fact]
    public async Task DispatchNotifications_should_retry_an_email_the_server_refused()
    {
        using var bob = As(Requester);
        api.Smtp.RefuseNext(1);
        await SubmitOkAsync(bob, _production);

        var first = await api.DispatchAsync();
        api.Clock.Advance(Delivery.BackoffAfter(1));
        var retried = await api.DispatchAsync();

        first.Should().Be(new DispatchResult(Expanded: 1, Sent: 2, Failed: 1));
        retried.Should().Be(new DispatchResult(Expanded: 0, Sent: 1, Failed: 0));
        api.Smtp.Received.SelectMany(email => email.Recipients).Should().BeEquivalentTo(CarolEmail, ErinEmail);
    }

    [Fact]
    public async Task DispatchNotifications_should_give_a_message_up_after_its_last_attempt()
    {
        using var bob = As(Requester);
        var maxAttempts = new NotificationOptions().MaxAttempts;
        api.Webhooks.FailNext([.. Enumerable.Repeat(HttpStatusCode.ServiceUnavailable, maxAttempts + 1)]);
        await SubmitOkAsync(bob, _staging, profile: "write", duration: "01:00:00");

        for (var attempt = 0; attempt < maxAttempts + 1; attempt++)
        {
            await api.DispatchAsync();
            api.Clock.Advance(Delivery.LongestBackoff);
        }

        api.Webhooks.Received.Should().HaveCount(maxAttempts);
        var webhook = await ReadDeliveriesAsync(NotificationChannel.Webhook);
        webhook.Should().ContainSingle().Which.Should().Match<Delivery>(delivery =>
            delivery.Attempts == maxAttempts && delivery.AbandonedAt != null && delivery.SentAt == null
            && delivery.LastError!.Contains("503", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DispatchNotifications_should_send_each_message_once_when_two_replicas_dispatch_at_the_same_time()
    {
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _production);

        var results = await Task.WhenAll(api.DispatchAsync(), api.DispatchAsync());

        results.Sum(result => result.Expanded).Should().Be(1);
        results.Sum(result => result.Sent).Should().Be(3);
        api.Webhooks.Received.Should().ContainSingle();
        api.Smtp.Received.SelectMany(email => email.Recipients).Should().BeEquivalentTo(CarolEmail, ErinEmail);
    }

    [Fact]
    public async Task DispatchNotifications_should_forget_a_notification_sent_longer_ago_than_the_retention()
    {
        using var bob = As(Requester);
        await SubmitOkAsync(bob, _production);
        await api.DispatchAsync();

        api.Clock.Advance(new NotificationOptions().Retention + TimeSpan.FromMinutes(1));
        await api.DispatchAsync();

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        (await db.Notifications.CountAsync(Cancellation)).Should().Be(0);
        (await db.Deliveries.CountAsync(Cancellation)).Should().Be(0);
    }

    private HttpClient Admin() => api.Client(AdminSubject, roles: AdminRole);

    private HttpClient As(string subject, string? groups = null) => api.Client(subject, groups);

    private static string RequestPath(string route) => $"/requests/{IdOf(route)}";

    /// <summary>Sends what the outbox holds, then forgets what the fake servers received.</summary>
    private async Task FlushAsync()
    {
        await api.DispatchAsync();
        api.Smtp.Reset();
        api.Webhooks.Reset();
    }

    private async Task<IReadOnlyList<Delivery>> ReadDeliveriesAsync(NotificationChannel channel)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        return await db.Deliveries.AsNoTracking().Where(delivery => delivery.Channel == channel).ToListAsync(Cancellation);
    }
}
