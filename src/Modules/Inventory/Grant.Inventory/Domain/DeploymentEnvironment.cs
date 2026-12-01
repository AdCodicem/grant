using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;

namespace Grant.Inventory.Domain;

/// <summary>
/// An environment databases belong to: a free slug (<c>production</c>, <c>staging-eu</c>) and its
/// kind. Reclassifying an environment reclassifies every database in it at once.
/// </summary>
public sealed class DeploymentEnvironment : IAuditable
{
    private DeploymentEnvironment(EnvironmentName name, EnvironmentKind kind)
    {
        Name = name;
        Kind = kind;
    }

    /// <summary>The environment's slug, its identifier.</summary>
    public EnvironmentName Name { get; private set; }

    /// <summary>Whether the environment is production.</summary>
    public EnvironmentKind Kind { get; private set; }

    /// <inheritdoc />
    public UserId CreatedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public UserId ModifiedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset ModifiedAt { get; private set; }

    /// <summary>Defines an environment.</summary>
    public static DeploymentEnvironment Define(EnvironmentName name, EnvironmentKind kind)
        => new(name, Validated(kind));

    /// <summary>Changes the environment's kind.</summary>
    public void Classify(EnvironmentKind kind) => Kind = Validated(kind);

    private static EnvironmentKind Validated(EnvironmentKind kind)
        => Enum.IsDefined(kind) ? kind : throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown environment kind.");
}
