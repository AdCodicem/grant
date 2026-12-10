namespace Grant.SharedKernel.Messaging;

/// <summary>
/// An aggregate that raises integration events. On every save, the outbox interceptor takes its
/// pending events and writes them to the module's outbox, in the same transaction.
/// </summary>
public interface IPublishesEvents
{
    /// <summary>Hands over the events raised since the last call, and forgets them.</summary>
    IReadOnlyList<IntegrationEvent> DequeueEvents();
}

/// <summary>
/// The pending events of an aggregate, kept in a private field that EF Core does not map:
/// <c>private readonly PendingEvents _events = new();</c>.
/// </summary>
public sealed class PendingEvents
{
    private readonly List<IntegrationEvent> _events = [];

    /// <summary>Raises <paramref name="integrationEvent"/>, to be written with the next save.</summary>
    public void Raise(IntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        _events.Add(integrationEvent);
    }

    /// <summary>Hands over the pending events and forgets them.</summary>
    public IReadOnlyList<IntegrationEvent> Dequeue()
    {
        var events = _events.ToArray();
        _events.Clear();
        return events;
    }
}
