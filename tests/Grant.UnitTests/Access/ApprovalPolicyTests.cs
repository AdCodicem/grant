using Grant.Access.Domain;
using Grant.Inventory.Contracts;

namespace Grant.UnitTests.Access;

public sealed class ApprovalPolicyTests
{
    private static AccessDuration Hours(int hours) => AccessDuration.Create(TimeSpan.FromHours(hours));

    [Fact]
    public void DefaultFor_should_ask_one_approval_for_eight_hours_and_never_approve_alone_when_the_kind_is_production()
    {
        var policy = ApprovalPolicy.DefaultFor(EnvironmentKind.Production);

        policy.Approvals.Should().Be(RequiredApprovals.Create(1));
        policy.MaxDuration.Should().Be(Hours(8));
        policy.AutoApproval.Should().BeNull();
    }

    [Fact]
    public void DefaultFor_should_approve_reading_for_a_day_alone_when_the_kind_is_non_production()
    {
        var policy = ApprovalPolicy.DefaultFor(EnvironmentKind.NonProduction);

        policy.Approvals.Should().Be(RequiredApprovals.Create(1));
        policy.MaxDuration.Should().Be(AccessDuration.Create(TimeSpan.FromDays(7)));
        policy.AutoApproval.Should().Be(new AutoApproval(AccessProfile.Read, AccessDuration.Create(TimeSpan.FromDays(1))));
    }

    [Fact]
    public void Create_should_throw_when_the_auto_approval_lasts_longer_than_the_longest_duration()
    {
        var create = () => ApprovalPolicy.Create(RequiredApprovals.Create(1), Hours(8), new AutoApproval(AccessProfile.Read, Hours(9)));

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_should_throw_when_the_auto_approval_names_an_unknown_profile()
    {
        var create = () => ApprovalPolicy.Create(RequiredApprovals.Create(1), Hours(8), new AutoApproval((AccessProfile)42, Hours(1)));

        create.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(AccessProfile.Read, 1, true)]
    [InlineData(AccessProfile.Write, 4, true)]
    [InlineData(AccessProfile.Write, 5, false)]
    [InlineData(AccessProfile.Admin, 1, false)]
    public void ApprovesAlone_should_hold_up_to_the_profile_and_the_duration(AccessProfile profile, int hours, bool approvesAlone)
    {
        var policy = ApprovalPolicy.Create(RequiredApprovals.Create(2), Hours(8), new AutoApproval(AccessProfile.Write, Hours(4)));

        policy.ApprovesAlone(profile, Hours(hours)).Should().Be(approvesAlone);
    }

    [Fact]
    public void ApprovesAlone_should_be_false_when_the_policy_never_approves_alone()
    {
        var policy = ApprovalPolicy.Create(RequiredApprovals.Create(1), Hours(8), autoApproval: null);

        policy.ApprovesAlone(AccessProfile.Read, AccessDuration.Create(TimeSpan.FromMinutes(15))).Should().BeFalse();
    }
}
