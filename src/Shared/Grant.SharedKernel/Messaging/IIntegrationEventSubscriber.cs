namespace Grant.SharedKernel.Messaging;

/// <summary>
/// A subscriber to <typeparamref name="TEvent"/>, registered scoped in the container. The relay
/// gives it each event of that type, or of a type derived from it, at least once: it must drop an
/// event it already handled, by <see cref="IntegrationEvent.Id"/>. A subscriber to
/// <see cref="IntegrationEvent"/> itself hears every event.
/// </summary>
/// <typeparam name="TEvent">The events it hears.</typeparam>
public interface IIntegrationEventSubscriber<in TEvent>
    where TEvent : IntegrationEvent
{
    /// <summary>
    /// Handles the event. An exception makes the relay retry it later, with every other subscriber,
    /// and hold the events behind it.
    /// </summary>
    ValueTask HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
