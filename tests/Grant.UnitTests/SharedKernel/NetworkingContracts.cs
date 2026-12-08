using AdCodicem.ValueObjects.Testing;
using Grant.SharedKernel.Networking;

namespace Grant.UnitTests.SharedKernel;

public sealed class HostNameContract : ValueObjectContract<HostName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["sales-db.internal.example", "10.0.0.12", "fe80::1", "::1", "fd00::", "::ffff:10.0.0.12", "DB01"];

    protected override IEnumerable<string> RejectedValues => ["", "db 01", "-db", "db.", "db/01", ":", "db:01", "fe80::g1"];

    protected override bool DerivesRejectedValues => true;
}

public sealed class PortNumberContract : ValueObjectContract<PortNumber, int>
{
    protected override IEnumerable<int> AcceptedValues => [1, 1433, 5432, 65535];

    protected override IEnumerable<int> RejectedValues => [0, -1, 65536];

    protected override bool DerivesRejectedValues => true;
}
