using AdCodicem.ValueObjects.Testing;
using Grant.SharedKernel.Auditing;

namespace Grant.UnitTests.SharedKernel;

public sealed class UserIdContract : ValueObjectContract<UserId, string>
{
    protected override IEnumerable<string> AcceptedValues => ["system", "8b5e3d6a-1f2c-4e7b-9a0d-3c4b5a6d7e8f", "auth0|5f7c8ec7c33c6c004bbafe82"];

    protected override IEnumerable<string> RejectedValues => ["", "with space", "é"];

    protected override bool DerivesRejectedValues => true;
}
