using AdCodicem.ValueObjects.Testing;
using Grant.SharedKernel.Identity;

namespace Grant.UnitTests.SharedKernel;

public sealed class GroupNameContract : ValueObjectContract<GroupName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["sales-dba", "/teams/Sales DBAs", "0b9a4f3c-6e1d-4f8e-9a35-1b9d0c6e7f84", " dba "];

    protected override IEnumerable<string> RejectedValues => ["", "   ", "dba\nadmin", "tab\there", new string('x', 256)];

    protected override bool DerivesRejectedValues => true;
}
