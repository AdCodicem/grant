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

public sealed class AccessRequestIdContract : ValueObjectContract<AccessRequestId, Guid>
{
    protected override IEnumerable<Guid> AcceptedValues => [new Guid("0194f0c2-7a10-7d2e-8b3c-4d5e6f708192")];

    // Any identifier is accepted: AccessRequestId.New makes them, the database keeps them.
    protected override IEnumerable<Guid> RejectedValues => [];
}

public sealed class RequestReasonContract : ValueObjectContract<RequestReason, string>
{
    protected override IEnumerable<string> AcceptedValues => ["Investigate INC-4211", "  Monthly report  "];

    protected override IEnumerable<string> RejectedValues => ["", "   ", new string('x', 1001)];

    protected override bool DerivesRejectedValues => true;
}

public sealed class DecisionCommentContract : ValueObjectContract<DecisionComment, string>
{
    protected override IEnumerable<string> AcceptedValues => ["Read is enough.", " Not for production. "];

    protected override IEnumerable<string> RejectedValues => ["", "  ", new string('x', 1001)];

    protected override bool DerivesRejectedValues => true;
}
