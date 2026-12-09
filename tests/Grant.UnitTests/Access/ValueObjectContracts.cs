using AdCodicem.ValueObjects.Testing;
using Grant.Access.Domain;

namespace Grant.UnitTests.Access;

public sealed class AccessDurationContract : ValueObjectContract<AccessDuration, TimeSpan>
{
    protected override IEnumerable<TimeSpan> AcceptedValues =>
        [TimeSpan.FromMinutes(15), TimeSpan.FromHours(8), TimeSpan.FromDays(7), TimeSpan.FromDays(90)];

    protected override IEnumerable<TimeSpan> RejectedValues =>
        [TimeSpan.Zero, TimeSpan.FromMinutes(14), TimeSpan.FromDays(90) + TimeSpan.FromMinutes(1), TimeSpan.FromHours(1) + TimeSpan.FromSeconds(30)];

    protected override bool DerivesRejectedValues => true;
}

public sealed class RequiredApprovalsContract : ValueObjectContract<RequiredApprovals, int>
{
    protected override IEnumerable<int> AcceptedValues => [1, 2];

    protected override IEnumerable<int> RejectedValues => [0, 3, -1];

    protected override bool DerivesRejectedValues => true;
}
