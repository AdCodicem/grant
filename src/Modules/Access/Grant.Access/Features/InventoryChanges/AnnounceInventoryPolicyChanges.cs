using Grant.Access.Domain;
using Grant.Access.Features.Policies;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Messaging;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Access.Features.InventoryChanges;

/// <summary>
/// Announces, as a <c>policy.changed</c> notification, the policy in force that an inventory change
/// changed: an environment reclassified, for its databases without a policy of their own, or a
/// database without one moved to an environment of another kind. The notification and the event's
/// processed marker are written in one transaction, so a second delivery of the event announces
/// nothing (ADR 5).
/// </summary>
internal sealed class AnnounceInventoryPolicyChanges(AccessDbContext db, ISender sender, IntegrationEventTypes types, TimeProvider clock)
    : IIntegrationEventSubscriber<EnvironmentReclassifiedEvent>, IIntegrationEventSubscriber<DatabaseMovedEvent>
{
    /// <inheritdoc />
    public async ValueTask HandleAsync(EnvironmentReclassifiedEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (await AlreadyProcessedAsync(integrationEvent, cancellationToken))
        {
            return;
        }

        if (integrationEvent.PreviousKind != integrationEvent.Kind
            && await AnyFollowsItsKindAsync(await sender.Send(new ListGovernedDatabasesInEnvironment(integrationEvent.Name), cancellationToken), cancellationToken))
        {
            db.Notifications.Add(Notification.EnvironmentReclassified(
                integrationEvent.Id,
                integrationEvent.Name,
                integrationEvent.PreviousKind,
                integrationEvent.Kind,
                await db.ForKindAsync(integrationEvent.Kind, cancellationToken),
                integrationEvent.Actor,
                integrationEvent.OccurredAt));
        }

        await MarkProcessedAsync(integrationEvent, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(DatabaseMovedEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (await AlreadyProcessedAsync(integrationEvent, cancellationToken))
        {
            return;
        }

        if (integrationEvent.KindChanged
            && await sender.Send(new GetRequestableDatabase(integrationEvent.DatabaseId), cancellationToken) is { IsRetired: false } database
            && await AnyFollowsItsKindAsync([database], cancellationToken))
        {
            db.Notifications.Add(Notification.DatabaseMoved(
                integrationEvent.Id,
                integrationEvent.DatabaseId,
                integrationEvent.PreviousEnvironment,
                integrationEvent.PreviousKind,
                integrationEvent.Environment,
                integrationEvent.Kind,
                await db.ForKindAsync(integrationEvent.Kind, cancellationToken),
                integrationEvent.Actor,
                integrationEvent.OccurredAt));
        }

        await MarkProcessedAsync(integrationEvent, cancellationToken);
    }

    private Task<bool> AlreadyProcessedAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
        => db.ProcessedEvents.AsNoTracking().AnyAsync(processed => processed.Id == integrationEvent.Id, cancellationToken);

    /// <summary>Whether one of <paramref name="databases"/> has no policy of its own, and so follows its kind's.</summary>
    private async Task<bool> AnyFollowsItsKindAsync(IReadOnlyList<RequestableDatabase> databases, CancellationToken cancellationToken)
    {
        DatabaseId[] ids = [.. databases.Where(database => !database.IsRetired).Select(database => database.Id)];
        if (ids.Length == 0)
        {
            return false;
        }

        var withOwnPolicy = await db.DatabasePolicies.AsNoTracking().CountAsync(policy => ids.Contains(policy.DatabaseId), cancellationToken);
        return withOwnPolicy < ids.Length;
    }

    private async Task MarkProcessedAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        db.ProcessedEvents.Add(ProcessedEvent.Of(integrationEvent.Id, types.NameOf(integrationEvent.GetType()), clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }
}
