using Grant.SharedKernel.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Grant.SharedKernel.Messaging;

/// <summary>
/// Writes the integration events of the tracked aggregates to the module's outbox in the
/// transaction of the save, so that no change can forget its events and no event outlives a
/// change rolled back.
/// </summary>
public sealed class OutboxInterceptor(IntegrationEventTypes types, IAuditSourceAccessor? callSources = null) : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Write(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Write(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Write(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Listed before adding: adding changes the tracker.
        var sources = context.ChangeTracker.Entries<IPublishesEvents>().Select(entry => entry.Entity).ToList();
        foreach (var source in sources)
        {
            foreach (var integrationEvent in source.DequeueEvents())
            {
                context.Add(OutboxMessage.Of(integrationEvent with { Source = integrationEvent.Source ?? callSources?.Current }, types));
            }
        }
    }
}

/// <summary>Publishes an event that no aggregate raises, such as the outcome of a check that saves nothing else.</summary>
public static class OutboxPublishing
{
    /// <summary>
    /// Adds <paramref name="integrationEvent"/> to the context's outbox, written with its next save.
    /// </summary>
    public static void Publish(this DbContext context, IntegrationEvent integrationEvent, IntegrationEventTypes types)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Add(OutboxMessage.Of(integrationEvent, types));
    }
}
