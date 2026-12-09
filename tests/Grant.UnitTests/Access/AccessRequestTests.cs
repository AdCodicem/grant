using Grant.Access.Domain;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;

namespace Grant.UnitTests.Access;

public sealed class AccessRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly UserId Requester = UserId.Create("bob");
    private static readonly UserId Carol = UserId.Create("carol");
    private static readonly UserId Erin = UserId.Create("erin");
    private static readonly TimeSpan PendingLifetime = TimeSpan.FromHours(24);

    private static AccessDuration Hours(int hours) => AccessDuration.Create(TimeSpan.FromHours(hours));

    private static ApprovalPolicy Policy(int approvals = 1, AutoApproval? autoApproval = null)
        => ApprovalPolicy.Create(RequiredApprovals.Create(approvals), Hours(8), autoApproval);

    private static AccessRequest Submit(ApprovalPolicy? policy = null, AccessProfile profile = AccessProfile.Write, int hours = 4, DateTimeOffset? start = null)
        => AccessRequest.Submit(
            AccessRequestId.New(Now),
            DatabaseId.New(Now),
            Requester,
            profile,
            Hours(hours),
            RequestReason.Create("Investigate INC-4211"),
            start,
            policy ?? Policy(),
            PolicySource.EnvironmentKind,
            Now,
            PendingLifetime);

    [Fact]
    public void Submit_should_leave_the_request_pending_until_its_lifetime_ends_when_the_policy_does_not_approve_it_alone()
    {
        var request = Submit();

        request.StatusAt(Now).Should().Be(RequestStatus.Pending);
        request.LapsesAt.Should().Be(Now + PendingLifetime);
        request.GrantStateAt(Now).Should().BeNull();
        request.History.Select(step => step.Kind).Should().Equal(RequestEventKind.Submitted);
    }

    [Fact]
    public void Submit_should_grant_at_once_when_the_policy_approves_the_request_alone()
    {
        var request = Submit(Policy(autoApproval: new AutoApproval(AccessProfile.Read, Hours(4))), AccessProfile.Read);

        request.StatusAt(Now).Should().Be(RequestStatus.Approved);
        request.GrantStateAt(Now).Should().Be(GrantState.Active);
        request.GrantStart.Should().Be(Now);
        request.GrantEnd.Should().Be(Now.AddHours(4));
        request.History.Select(step => step.Kind).Should().Equal(RequestEventKind.Submitted, RequestEventKind.ApprovedByPolicy);
        request.History[1].Actor.Should().BeNull();
    }

    [Fact]
    public void Submit_should_throw_when_the_duration_exceeds_the_policy()
    {
        var submit = () => Submit(hours: 9);

        submit.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    [InlineData(30 * 24 * 60 + 1)]
    public void Submit_should_throw_when_the_start_is_not_ahead_within_30_days(int minutesAhead)
    {
        var submit = () => Submit(start: Now.AddMinutes(minutesAhead));

        submit.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Submit_should_lapse_a_scheduled_request_at_the_end_of_its_window()
    {
        var request = Submit(start: Now.AddDays(2));

        request.LapsesAt.Should().Be(Now.AddDays(2).AddHours(4));
    }

    [Fact]
    public void StatusAt_should_read_lapsed_once_the_deadline_passed_before_the_sweep_records_it()
    {
        var request = Submit();

        request.StatusAt(Now + PendingLifetime).Should().Be(RequestStatus.Lapsed);
        request.Status.Should().Be(RequestStatus.Pending);
        request.RecordLapse(Now + PendingLifetime + TimeSpan.FromMinutes(3)).Should().BeTrue();
        request.Status.Should().Be(RequestStatus.Lapsed);
        request.History[^1].At.Should().Be(Now + PendingLifetime);
    }

    [Fact]
    public void Approve_should_grant_from_the_approval_for_the_duration_when_the_request_is_immediate()
    {
        var request = Submit();
        var approvedAt = Now.AddHours(1);

        request.Approve(Carol, DecisionComment.Create("Fine."), approvedAt);

        request.StatusAt(approvedAt).Should().Be(RequestStatus.Approved);
        request.GrantStart.Should().Be(approvedAt);
        request.GrantEnd.Should().Be(approvedAt.AddHours(4));
        request.History[^1].Should().BeEquivalentTo(new { Kind = RequestEventKind.Approved, Actor = (UserId?)Carol });
    }

    [Fact]
    public void Approve_should_wait_for_a_second_owner_when_the_policy_needs_two_approvals()
    {
        var request = Submit(Policy(approvals: 2));

        request.Approve(Carol, comment: null, Now);
        request.StatusAt(Now).Should().Be(RequestStatus.Pending);
        request.Approve(Erin, comment: null, Now);

        request.StatusAt(Now).Should().Be(RequestStatus.Approved);
        request.ApprovalsReceived.Should().Be(2);
    }

    [Fact]
    public void Approve_should_throw_when_the_same_owner_approves_twice()
    {
        var request = Submit(Policy(approvals: 2));
        request.Approve(Carol, comment: null, Now);

        var approveAgain = () => request.Approve(Carol, comment: null, Now);

        approveAgain.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Approve_should_throw_when_the_approver_is_the_requester()
    {
        var request = Submit();

        var approve = () => request.Approve(Requester, comment: null, Now);

        approve.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Approve_should_throw_when_the_request_lapsed()
    {
        var request = Submit();

        var approve = () => request.Approve(Carol, comment: null, Now + PendingLifetime);

        approve.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Approve_should_keep_the_scheduled_window_when_approved_before_its_start()
    {
        var start = Now.AddDays(1);
        var request = Submit(start: start);

        request.Approve(Carol, comment: null, Now);

        request.GrantStateAt(Now).Should().Be(GrantState.Scheduled);
        request.GrantStart.Should().Be(start);
        request.GrantEnd.Should().Be(start.AddHours(4));
        request.GrantStateAt(start).Should().Be(GrantState.Active);
    }

    [Fact]
    public void Approve_should_cover_what_remains_of_the_window_when_approved_after_its_start()
    {
        var start = Now.AddDays(1);
        var request = Submit(start: start);
        var approvedAt = start.AddHours(1);

        request.Approve(Carol, comment: null, approvedAt);

        request.GrantStart.Should().Be(approvedAt);
        request.GrantEnd.Should().Be(start.AddHours(4));
    }

    [Fact]
    public void GrantStateAt_should_read_expired_at_the_end_before_the_sweep_records_it()
    {
        var request = Submit();
        request.Approve(Carol, comment: null, Now);

        request.GrantStateAt(Now.AddHours(4)).Should().Be(GrantState.Expired);
        request.IsOpenAt(Now.AddHours(4)).Should().BeFalse();
        request.RecordExpiry(Now.AddHours(5)).Should().BeTrue();
        request.ClosedAs.Should().Be(GrantState.Expired);
        request.ClosedAt.Should().Be(Now.AddHours(4));
        request.RecordExpiry(Now.AddHours(6)).Should().BeFalse();
    }

    [Fact]
    public void Refuse_should_refuse_the_request_with_its_comment()
    {
        var request = Submit(Policy(approvals: 2));
        request.Approve(Carol, comment: null, Now);

        request.Refuse(Erin, DecisionComment.Create("Not for this ticket."), Now);

        request.StatusAt(Now).Should().Be(RequestStatus.Refused);
        request.History[^1].Comment.Should().Be(DecisionComment.Create("Not for this ticket."));
    }

    [Fact]
    public void Cancel_should_throw_when_the_request_was_decided()
    {
        var request = Submit();
        request.Approve(Carol, comment: null, Now);

        var cancel = () => request.Cancel(Now);

        cancel.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Relinquish_should_close_an_active_grant()
    {
        var request = Submit();
        request.Approve(Carol, comment: null, Now);

        request.Relinquish(Now.AddHours(1));

        request.GrantStateAt(Now.AddHours(2)).Should().Be(GrantState.Relinquished);
        request.ClosedAt.Should().Be(Now.AddHours(1));
        request.RecordExpiry(Now.AddHours(5)).Should().BeFalse();
    }

    [Fact]
    public void Revoke_should_throw_when_the_grant_expired()
    {
        var request = Submit();
        request.Approve(Carol, comment: null, Now);

        var revoke = () => request.Revoke(Carol, DecisionComment.Create("Left the team."), Now.AddHours(4));

        revoke.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Policy_should_keep_the_policy_of_the_submission()
    {
        var policy = Policy(approvals: 2, autoApproval: new AutoApproval(AccessProfile.Read, Hours(1)));

        var request = Submit(policy);

        request.Policy.Should().Be(policy);
    }
}
