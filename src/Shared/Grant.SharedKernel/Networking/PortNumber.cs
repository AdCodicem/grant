using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.SharedKernel.Networking;

/// <summary>The TCP port a database server listens on.</summary>
[ValueObject<int>(Description = "TCP port the database server listens on.")]
public readonly partial struct PortNumber
    : IValueObjectMinimum<int>, IValueObjectMaximum<int>, IValueObjectExample<PortNumber>
{
    /// <inheritdoc />
    public static int Minimum => 1;

    /// <inheritdoc />
    public static int Maximum => 65535;

    /// <inheritdoc />
    public static PortNumber Example => Create(5432);
}
