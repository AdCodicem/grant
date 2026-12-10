using System.Text.Json.Nodes;
using Grant.Access.Contracts;
using Grant.Access.Domain;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;

namespace Grant.UnitTests.Access;

public sealed class AccessEventsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly UserId Requester = UserId.Create("bob");
    private static readonly UserId Carol = UserId.Create("carol");
    private static readonly UserId Erin = UserId.Create("erin");
    private static readonly DatabaseId Database = DatabaseId.New(Now);

    private static AccessDuration Hours(int hours) => AccessDuration.Create(TimeSpan.FromHours(hours));

    private static ApprovalPolicy Policy(int approvals = 1, AutoApproval? autoApproval = null)
        => ApprovalPolicy.Create(RequiredApprovals.Create(approvals), Hours(8), autoApproval);

    private static AccessRequest Submit(ApprovalPolicy? policy = null, AccessProfile profile = AccessProfile.Write, DateTimeOffset? start = null)
        => AccessRequest.Submit(
            AccessRequestId.New(Now),
            Database,
            Requester,
            profile,
            Hours(4),
            RequestReason.Create("Investigate INC-4211"),
            start,
            policy ?? Policy(),
            PolicySource.Database,
            Now,
            TimeSpan.FromHours(24));

    [Fact]
    public void Submit_should_raise_a_submitted_event_with_the_request_and_its_reason()
    {
        var request = Submit();

        var submitted = Assert.IsType<RequestSubmitted>(Assert.Single(request.DequeueEvents()));

        submitted.Id.Should().Be(request.History[0].Id);
        submitted.Actor.Should().Be(Requester);
        submitted.OccurredAt.Should().Be(Now);
        submitted.RequestId.Should().Be(request.Id.Value);
        submitted.DatabaseId.Should().Be(Database);
        submitted.Profile.Should().Be(AccessProfile.Write);
        submitted.Duration.Should().Be(TimeSpan.FromHours(4));
        submitted.ApprovalsRequired.Should().Be(1);
        submitted.ApprovalsReceived.Should().Be(0);
        submitted.GrantStart.Should().BeNull();
        submitted.Policy.Should().Be(new PolicyTerms(1, TimeSpan.FromHours(8), null));
        submitted.PolicySource.Should().Be("database");
        submitted.Reason.Should().Be("Investigate INC-4211");
        submitted.Targets.Should().Equal(new AuditTarget(AuditTarget.Request, request.Id.Value.ToString()), new AuditTarget(AuditTarget.Database, Database.Value.ToString()));
        request.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void Submit_should_raise_an_approval_by_grant_with_the_grant_when_the_policy_approves_alone()
    {
        var request = Submit(Policy(autoApproval: new AutoApproval(AccessProfile.Read, Hours(4))), AccessProfile.Read);

        var events = request.DequeueEvents();

        events.Select(raised => raised.GetType()).Should().Equal(typeof(RequestSubmitted), typeof(RequestApproved));
        var approved = (RequestApproved)events[1];
        approved.Actor.Should().Be(UserId.System);
        approved.ByPolicy.Should().BeTrue();
        approved.Granted.Should().BeTrue();
        approved.GrantStart.Should().Be(Now);
        approved.GrantEnd.Should().Be(Now.AddHours(4));
        approved.Policy.AutoApproval.Should().Be(new AutoApprovalTerms(AccessProfile.Read, TimeSpan.FromHours(4)));
        approved.Reason.Should().BeNull();
    }

    [Fact]
    public void Approve_should_raise_an_approval_that_grants_only_once_the_last_owner_approved()
    {
        var request = Submit(Policy(approvals: 2));
        request.DequeueEvents();

        request.Approve(Carol, DecisionComment.Create("Fine by me."), Now);
        request.Approve(Erin, comment: null, Now);
        var events = request.DequeueEvents().Cast<RequestApproved>().ToList();

        events.Select(approved => (approved.Actor, approved.ByPolicy, approved.Granted, approved.ApprovalsReceived))
            .Should().Equal((Carol, false, false, 1), (Erin, false, true, 2));
        events[0].Reason.Should().Be("Fine by me.");
        events[0].GrantEnd.Should().BeNull();
        events[1].GrantEnd.Should().Be(Now.AddHours(4));
    }

    [Fact]
    public void Decisions_should_raise_their_event_with_the_comment_as_the_reason()
    {
        var refused = Submit();
        refused.Refuse(Carol, DecisionComment.Create("Use the replica."), Now);
        var revoked = Submit(Policy(autoApproval: new AutoApproval(AccessProfile.Write, Hours(4))));
        revoked.Revoke(Carol, DecisionComment.Create("Left the team."), Now.AddHours(1));

        var refusal = Assert.IsType<RequestRefused>(refused.DequeueEvents()[^1]);
        var revocation = Assert.IsType<GrantRevoked>(revoked.DequeueEvents()[^1]);

        (refusal.Actor, refusal.Reason).Should().Be((Carol, "Use the replica."));
        (revocation.Actor, revocation.Reason, revocation.OccurredAt).Should().Be((Carol, "Left the team.", Now.AddHours(1)));
    }

    [Fact]
    public void Requester_actions_should_raise_their_event_with_the_requester_as_actor()
    {
        var cancelled = Submit();
        cancelled.Cancel(Now);
        var relinquished = Submit(Policy(autoApproval: new AutoApproval(AccessProfile.Write, Hours(4))));
        relinquished.Relinquish(Now);

        Assert.IsType<RequestCancelled>(cancelled.DequeueEvents()[^1]).Actor.Should().Be(Requester);
        Assert.IsType<GrantRelinquished>(relinquished.DequeueEvents()[^1]).Actor.Should().Be(Requester);
    }

    [Fact]
    public void Sweep_records_should_raise_their_event_with_grant_as_actor_at_the_deadline()
    {
        var lapsing = Submit();
        var expiring = Submit(Policy(autoApproval: new AutoApproval(AccessProfile.Write, Hours(4))));
        lapsing.DequeueEvents();
        expiring.DequeueEvents();

        lapsing.RecordLapse(Now.AddDays(2));
        expiring.RecordExpiry(Now.AddDays(2));
        lapsing.RecordLapse(Now.AddDays(3));

        var lapse = Assert.IsType<RequestLapsed>(Assert.Single(lapsing.DequeueEvents()));
        var expiry = Assert.IsType<GrantExpired>(Assert.Single(expiring.DequeueEvents()));
        (lapse.Actor, lapse.OccurredAt).Should().Be((UserId.System, Now.AddHours(24)));
        (expiry.Actor, expiry.OccurredAt).Should().Be((UserId.System, Now.AddHours(4)));
    }

    [Fact]
    public void A_refused_step_should_raise_nothing()
    {
        var request = Submit();
        request.DequeueEvents();

        var approveOwn = () => request.Approve(Requester, comment: null, Now);

        approveOwn.Should().Throw<InvalidOperationException>();
        request.DequeueEvents().Should().BeEmpty();
    }

    [Fact]
    public void KindPolicy_should_raise_a_change_when_defined_and_when_changed()
    {
        var policy = KindPolicy.Define(EnvironmentKind.NonProduction, Policy(), Carol, Now);
        policy.Change(Policy(approvals: 2), Erin, Now.AddHours(1));

        var events = policy.DequeueEvents().Cast<KindPolicyChanged>().ToList();

        events.Select(changed => (changed.Actor, changed.Kind, changed.Policy.Approvals))
            .Should().Equal((Carol, EnvironmentKind.NonProduction, 1), (Erin, EnvironmentKind.NonProduction, 2));
        events[0].Targets.Should().Equal(new AuditTarget(AuditTarget.EnvironmentKind, "non-production"));
    }

    [Fact]
    public void DatabasePolicy_should_say_whether_a_change_replaced_one_and_raise_its_removal()
    {
        var policy = DatabasePolicy.Define(Database, Policy(), Carol, Now);
        policy.Change(Policy(approvals: 2), Carol, Now);
        policy.Remove(Erin, Now);

        var events = policy.DequeueEvents();

        events.OfType<DatabasePolicyChanged>().Select(changed => changed.Replaced).Should().Equal(false, true);
        var removed = Assert.IsType<DatabasePolicyRemoved>(events[^1]);
        (removed.Actor, removed.DatabaseId, removed.Policy.Approvals).Should().Be((Erin, Database, 2));
        removed.Targets.Should().Equal(new AuditTarget(AuditTarget.Database, Database.Value.ToString()));
    }

    [Fact]
    public void A_request_event_should_keep_its_reason_out_of_its_own_fields_and_survive_the_outbox()
    {
        var types = new IntegrationEventTypes();
        types.AddFrom(typeof(AccessRequestEvent).Assembly);
        var request = Submit();
        request.Refuse(Carol, DecisionComment.Create("Use the replica."), Now);
        var refused = request.DequeueEvents()[^1];

        var payload = IntegrationEventTypes.Serialize(refused);
        var read = types.Deserialize(types.NameOf(refused.GetType()), payload);

        read.Should().Be(refused);
        read.Reason.Should().Be("Use the replica.");
        var json = JsonNode.Parse(payload)!.AsObject();
        json.Select(member => member.Key).Should().Contain("reason").And.NotContain("comment");
        types.NameOf(typeof(RequestRefused)).Should().Be("access.request.refused");
    }
}
