using System.Net;
using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.IntegrationTests.Audit;
using Grant.IntegrationTests.Inventory;
using Grant.SharedKernel.Auditing;
using static Grant.IntegrationTests.Access.AccessApi;

namespace Grant.IntegrationTests.Access;

/// <summary>What the audit trail records of each change of Access: its policies, requests and grants.</summary>
public sealed class AccessAuditTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string AdminSubject = InventoryApi.Admin;
    private const string AdminRole = InventoryApi.AdminRole;

    // Sales (production) and Sales (staging) are owned by carol, by name, and the sales-dba group;
    // they offer read and write. bob requests, erin is in sales-dba.
    private const string Requester = "bob";
    private const string Owner = "carol";
    private const string GroupOwner = "erin";
    private const string OwnerGroup = "sales-dba";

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
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private HttpClient Admin() => api.Client(AdminSubject, roles: AdminRole);

    private HttpClient As(string subject, string? groups = null) => api.Client(subject, groups);

    private static void ShouldBeAChange(AuditRecord record, string actor)
    {
        record.Actor.Value.Should().Be(actor);
        record.Category.Should().Be(AuditCategory.Change);
        record.Outcome.Should().Be(AuditOutcome.Succeeded);
    }

    private static void ShouldConcern(AuditRecord record, string requestRoute, string databaseRoute)
        => AuditApi.TargetsOf(record).Should().Equal($"{AuditTarget.Request}:{IdOf(requestRoute)}", $"{AuditTarget.Database}:{IdOf(databaseRoute)}");

    [Fact]
    public async Task ChangeKindPolicy_should_record_the_kind_and_its_new_policy()
    {
        using var admin = Admin();
        using var changed = await PutAsync(admin, $"{Policies}/non-production", new { approvals = 2, maxDuration = "2.00:00:00", autoApproval = new { upTo = "read", maxDuration = "04:00:00" } });
        changed.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("access.kind-policy.changed");

        ShouldBeAChange(record, AdminSubject);
        AuditApi.TargetsOf(record).Should().Equal("environment-kind:non-production");
        record.TraceId.Should().NotBeNull();
        var details = AuditApi.DetailsOf(record);
        ((string?)details["kind"]).Should().Be("non-production");
        JsonNode.DeepEquals(details["policy"], JsonNode.Parse("""{"approvals":2,"maxDuration":"2.00:00:00","autoApproval":{"upTo":"read","maxDuration":"04:00:00"}}""")).Should().BeTrue();
    }

    [Fact]
    public async Task ChangeDatabasePolicy_should_record_whether_it_replaced_the_databases_own_policy()
    {
        using var carol = As(Owner);
        using var given = await PutAsync(carol, PolicyOf(_production), new { approvals = 1, maxDuration = "04:00:00", autoApproval = (object?)null });
        var version = given.Headers.ETag!.Tag.Trim('"');
        using var replaced = await PutAsync(carol, PolicyOf(_production), new { approvals = 2, maxDuration = "04:00:00", autoApproval = (object?)null }, version);
        replaced.StatusCode.Should().Be(HttpStatusCode.OK);

        var records = await api.AuditRecordsAsync("access.database-policy.changed");

        records.Should().HaveCount(2);
        records.Should().AllSatisfy(record =>
        {
            ShouldBeAChange(record, Owner);
            AuditApi.TargetsOf(record).Should().Equal($"database:{IdOf(_production)}");
        });
        records.Select(record => (bool?)AuditApi.DetailsOf(record)["replaced"]).Should().Equal(false, true);
        records.Select(record => (int?)AuditApi.DetailsOf(record)["policy"]!["approvals"]).Should().Equal(1, 2);
    }

    [Fact]
    public async Task RemoveDatabasePolicy_should_record_the_policy_removed()
    {
        using var admin = Admin();
        using var given = await PutAsync(admin, PolicyOf(_production), new { approvals = 2, maxDuration = "04:00:00", autoApproval = (object?)null });
        using var removed = await DeleteAsync(admin, PolicyOf(_production), given.Headers.ETag!.Tag.Trim('"'));
        removed.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("access.database-policy.removed");

        ShouldBeAChange(record, AdminSubject);
        AuditApi.TargetsOf(record).Should().Equal($"database:{IdOf(_production)}");
        ((int?)AuditApi.DetailsOf(record)["policy"]!["approvals"]).Should().Be(2);
    }

    [Fact]
    public async Task SubmitRequest_should_record_the_request_with_its_reason_and_the_policy_applied()
    {
        using var bob = As(Requester);
        var start = GrantApiFactory.Now.AddDays(1);
        var route = await SubmitOkAsync(bob, _production, start: start);

        var record = await api.SingleAuditRecordAsync("access.request.submitted");

        ShouldBeAChange(record, Requester);
        ShouldConcern(record, route, _production);
        record.Reason.Should().Be("Investigate INC-4211");
        var details = AuditApi.DetailsOf(record);
        ((string?)details["profile"]).Should().Be("write");
        ((string?)details["duration"]).Should().Be("04:00:00");
        ((DateTimeOffset?)details["requestedStart"]).Should().Be(start);
        ((int?)details["approvalsRequired"]).Should().Be(1);
        ((int?)details["approvalsReceived"]).Should().Be(0);
        ((string?)details["policySource"]).Should().Be("environment-kind");
        ((string?)details["policy"]!["maxDuration"]).Should().Be("08:00:00");
        details.ContainsKey("reason").Should().BeFalse();
    }

    [Fact]
    public async Task SubmitRequest_should_record_an_approval_by_grant_when_the_policy_approves_alone()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        var record = await api.SingleAuditRecordAsync("access.request.approved");

        ShouldBeAChange(record, UserId.System.Value);
        ShouldConcern(record, route, _staging);
        var details = AuditApi.DetailsOf(record);
        ((bool?)details["byPolicy"]).Should().BeTrue();
        ((bool?)details["granted"]).Should().BeTrue();
        ((string?)details["policySource"]).Should().Be("environment-kind");
        ((string?)details["policy"]!["autoApproval"]!["upTo"]).Should().Be("read");
        ((DateTimeOffset?)details["grantStart"]).Should().Be(GrantApiFactory.Now);
        ((DateTimeOffset?)details["grantEnd"]).Should().Be(GrantApiFactory.Now.AddHours(1));
    }

    [Fact]
    public async Task ApproveRequest_should_record_each_owners_approval_with_its_comment()
    {
        using var admin = Admin();
        using var twoApprovals = await PutAsync(admin, PolicyOf(_production), new { approvals = 2, maxDuration = "08:00:00", autoApproval = (object?)null });
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _production);

        using var first = await ActAsync(As(Owner), route, "approve", new { comment = "For INC-4211 only." });
        using var second = await ActAsync(As(GroupOwner, OwnerGroup), route, "approve");
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        var records = await api.AuditRecordsAsync("access.request.approved");

        records.Select(record => record.Actor.Value).Should().Equal(Owner, GroupOwner);
        records.Should().AllSatisfy(record => ShouldConcern(record, route, _production));
        records[0].Reason.Should().Be("For INC-4211 only.");
        records.Select(record => (bool?)AuditApi.DetailsOf(record)["granted"]).Should().Equal(false, true);
        records.Select(record => (int?)AuditApi.DetailsOf(record)["approvalsReceived"]).Should().Equal(1, 2);
        records.Should().AllSatisfy(record =>
        {
            ((bool?)AuditApi.DetailsOf(record)["byPolicy"]).Should().BeFalse();
            ((int?)AuditApi.DetailsOf(record)["approvalsRequired"]).Should().Be(2);
            ((string?)AuditApi.DetailsOf(record)["policySource"]).Should().Be("database");
        });
        ((DateTimeOffset?)AuditApi.DetailsOf(records[1])["grantEnd"]).Should().Be(GrantApiFactory.Now.AddHours(4));
    }

    [Fact]
    public async Task RefuseRequest_should_record_the_refusal_with_its_comment()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _production);

        using var refused = await ActAsync(As(Owner), route, "refuse", new { comment = "Use the replica." });
        refused.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("access.request.refused");

        ShouldBeAChange(record, Owner);
        ShouldConcern(record, route, _production);
        record.Reason.Should().Be("Use the replica.");
    }

    [Fact]
    public async Task RefuseRequest_should_record_nothing_when_the_decision_is_refused()
    {
        using var bob = As(Requester);
        using var carol = As(Owner);
        var route = await SubmitOkAsync(bob, _production);
        using var refused = await ActAsync(carol, route, "refuse", new { comment = "Use the replica." });

        using var ownApproval = await ActAsync(bob, route, "approve");
        using var afterRefusal = await ActAsync(carol, route, "approve");
        using var withoutComment = await ActAsync(carol, route, "refuse");
        using var byRequester = await ActAsync(bob, route, "revoke", new { reason = "Mine." });

        ownApproval.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        afterRefusal.StatusCode.Should().Be(HttpStatusCode.Conflict);
        withoutComment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        byRequester.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await api.AuditRecordsAsync()).Where(record => record.Action.StartsWith("access.", StringComparison.Ordinal))
            .Select(record => record.Action).Should().Equal("access.request.submitted", "access.request.refused");
    }

    [Fact]
    public async Task CancelRequest_should_record_the_cancellation_by_the_requester()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _production);

        using var cancelled = await ActAsync(bob, route, "cancel");
        cancelled.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("access.request.cancelled");

        ShouldBeAChange(record, Requester);
        ShouldConcern(record, route, _production);
        record.Reason.Should().BeNull();
    }

    [Fact]
    public async Task SweepRequests_should_record_a_lapse_by_grant_at_the_deadline()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _production);
        api.Clock.Advance(TimeSpan.FromHours(25));

        (await api.SweepAsync()).Lapsed.Should().Be(1);
        var record = await api.SingleAuditRecordAsync("access.request.lapsed");

        ShouldBeAChange(record, UserId.System.Value);
        ShouldConcern(record, route, _production);
        record.OccurredAt.Should().Be(GrantApiFactory.Now.AddHours(24));
        record.TraceId.Should().BeNull();
    }

    [Fact]
    public async Task SweepRequests_should_record_an_expiry_by_grant_at_the_end_of_the_grant()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");
        api.Clock.Advance(TimeSpan.FromHours(2));

        (await api.SweepAsync()).Expired.Should().Be(1);
        var record = await api.SingleAuditRecordAsync("access.grant.expired");

        ShouldBeAChange(record, UserId.System.Value);
        ShouldConcern(record, route, _staging);
        record.OccurredAt.Should().Be(GrantApiFactory.Now.AddHours(1));
        ((DateTimeOffset?)AuditApi.DetailsOf(record)["grantEnd"]).Should().Be(GrantApiFactory.Now.AddHours(1));
    }

    [Fact]
    public async Task RelinquishGrant_should_record_the_requester_giving_the_grant_up()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        using var relinquished = await ActAsync(bob, route, "relinquish");
        relinquished.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("access.grant.relinquished");

        ShouldBeAChange(record, Requester);
        ShouldConcern(record, route, _staging);
    }

    [Fact]
    public async Task RevokeGrant_should_record_the_revocation_with_its_reason()
    {
        using var bob = As(Requester);
        var route = await SubmitOkAsync(bob, _staging, profile: "read", duration: "01:00:00");

        using var revoked = await ActAsync(Admin(), route, "revoke", new { reason = "Incident." });
        revoked.StatusCode.Should().Be(HttpStatusCode.OK);

        var record = await api.SingleAuditRecordAsync("access.grant.revoked");

        ShouldBeAChange(record, AdminSubject);
        ShouldConcern(record, route, _staging);
        record.Reason.Should().Be("Incident.");
        ((string?)AuditApi.DetailsOf(record)["profile"]).Should().Be("read");
    }
}
