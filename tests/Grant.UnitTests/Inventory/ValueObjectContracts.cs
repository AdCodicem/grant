using AdCodicem.ValueObjects.Testing;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;

namespace Grant.UnitTests.Inventory;

public sealed class EnvironmentNameContract : ValueObjectContract<EnvironmentName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["production", "staging", "eu-west-1", " Production "];

    protected override IEnumerable<string> RejectedValues => ["", "prod env", "-staging", "staging-", "prod_1"];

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

public sealed class DatabaseIdContract : ValueObjectContract<DatabaseId, Guid>
{
    protected override IEnumerable<Guid> AcceptedValues =>
    [
        new Guid("0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f"),
        new Guid("01a22bae-b680-7b2c-b162-a73c96c9e59a"),
    ];

    // Any identifier is accepted: DatabaseId.New makes them, the database keeps them.
    protected override IEnumerable<Guid> RejectedValues => [];
}
