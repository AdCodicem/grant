using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;

namespace Grant.Inventory.Domain;

/// <summary>
/// An environment databases belong to: a free slug (<c>production</c>, <c>staging-eu</c>) and its
/// kind. Reclassifying an environment reclassifies every database in it at once.
/// </summary>
public sealed class DeploymentEnvironment : IAuditable, IPublishesEvents
{
    private readonly PendingEvents _events = new();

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
    public static DeploymentEnvironment Define(EnvironmentName name, EnvironmentKind kind, InventoryChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var environment = new DeploymentEnvironment(name, Validated(kind));
        environment._events.Raise(new EnvironmentDefinedEvent(name.Value, environment.Kind)
        {
            Id = change.NewEventId(),
            Actor = change.Actor,
            OccurredAt = change.At,
        });
        return environment;
    }

    /// <summary>Changes the environment's kind; giving the kind it already has changes nothing.</summary>
    public void Classify(EnvironmentKind kind, InventoryChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var previous = Kind;
        Kind = Validated(kind);
        if (Kind != previous)
        {
            _events.Raise(new EnvironmentReclassifiedEvent(Name.Value, previous, Kind)
            {
                Id = change.NewEventId(),
                Actor = change.Actor,
                OccurredAt = change.At,
            });
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<IntegrationEvent> DequeueEvents() => _events.Dequeue();

    private static EnvironmentKind Validated(EnvironmentKind kind)
        => Enum.IsDefined(kind) ? kind : throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown environment kind.");
}
