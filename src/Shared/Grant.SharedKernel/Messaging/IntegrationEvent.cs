using Grant.SharedKernel.Auditing;

namespace Grant.SharedKernel.Messaging;

/// <summary>
/// Something that happened in a module and that other modules hear of: written to the module's
/// outbox in the transaction of the change, then relayed to every subscriber at least once
/// (ADR 5). A concrete event is a sealed record in its module's <c>Contracts</c> project, named
/// by <see cref="IntegrationEventAttribute"/>.
/// </summary>
public abstract record IntegrationEvent
{
    /// <summary>
    /// The event's identifier, a version 7 UUID: subscribers drop an event they already handled by
    /// it, since the relay may deliver one twice.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>Who did it: a user's subject, or Grant itself.</summary>
    public required UserId Actor { get; init; }

    /// <summary>When it happened.</summary>
    public required DateTimeOffset OccurredAt { get; init; }
}

/// <summary>
/// Names an <see cref="IntegrationEvent"/> on the wire and in the outbox, as
/// <c>&lt;module&gt;.&lt;resource&gt;.&lt;verb&gt;</c>. The name never changes once released: the
/// outbox and the audit trail keep it.
/// </summary>
/// <param name="name">The event's stable name, such as <c>inventory.environment.reclassified</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class IntegrationEventAttribute(string name) : Attribute
{
    /// <summary>The event's stable name.</summary>
    public string Name { get; } = name;
}
