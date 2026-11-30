using AdCodicem.ValueObjects.Testing;
using Grant.Inventory.Domain;

namespace Grant.UnitTests.Inventory;

public sealed class EnvironmentNameContract : ValueObjectContract<EnvironmentName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["production", "staging", "eu-west-1", " Production "];

    protected override IEnumerable<string> RejectedValues => ["", "prod env", "-staging", "staging-", "prod_1"];

    protected override bool DerivesRejectedValues => true;
}

public sealed class HostNameContract : ValueObjectContract<HostName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["sales-db.internal.example", "10.0.0.12", "fe80::1", "DB01"];

    protected override IEnumerable<string> RejectedValues => ["", "db 01", "-db", "db.", "db/01"];

    protected override bool DerivesRejectedValues => true;
}

public sealed class PortNumberContract : ValueObjectContract<PortNumber, int>
{
    protected override IEnumerable<int> AcceptedValues => [1, 1433, 5432, 65535];

    protected override IEnumerable<int> RejectedValues => [0, -1, 65536];

    protected override bool DerivesRejectedValues => true;
}

public sealed class DatabaseNameContract : ValueObjectContract<DatabaseName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["Sales (production)", "  HR  "];

    protected override IEnumerable<string> RejectedValues => ["", new string('x', 101)];

    protected override bool DerivesRejectedValues => true;
}

public sealed class CatalogNameContract : ValueObjectContract<CatalogName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["sales", "HR_2026"];

    protected override IEnumerable<string> RejectedValues => ["", new string('x', 129)];

    protected override bool DerivesRejectedValues => true;
}
