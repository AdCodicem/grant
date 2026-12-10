using Grant.SharedKernel.Auditing;

namespace Grant.Inventory.Domain;

/// <summary>Who changes the inventory and when: the actor and time of the events a change raises.</summary>
/// <param name="Actor">Who makes the change: a user's subject, or Grant itself.</param>
/// <param name="At">When the change is made.</param>
public sealed record InventoryChange(UserId Actor, DateTimeOffset At)
{
    /// <summary>A change made now by the current actor.</summary>
    public static InventoryChange Now(ICurrentActor actor, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(clock);
        return new InventoryChange(actor.Id, clock.GetUtcNow());
    }

    /// <summary>A new event identifier, ordered by the change's time (UUID version 7).</summary>
    public Guid NewEventId() => Guid.CreateVersion7(At);
}
