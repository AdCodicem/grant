using Grant.Access.Domain;
using Grant.SharedKernel.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Grant.Access.Persistence;

/// <summary>
/// Writes the outbox in the transaction of the change it announces: a notification for each event
/// a request records, and for each policy given, changed or removed. No handler writes one by hand,
/// so no change that people hear of can forget to announce itself. Registered with the context: it
/// reads the actor of the current request.
/// </summary>
internal sealed class NotificationInterceptor(ICurrentActor actor, TimeProvider clock) : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Record(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Entries() detects the changes first. Listed before adding: adding changes the tracker.
        var tracker = context.ChangeTracker;
        var recorded = tracker.Entries<RequestEvent>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity).ToList();
        var policies = tracker.Entries<StoredPolicy>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => (entry.Entity, entry.State))
            .ToList();
        if (recorded.Count == 0 && policies.Count == 0)
        {
            return;
        }

        // A save that failed and is tried again must not announce its events twice.
        var announced = tracker.Entries<Notification>().Select(entry => entry.Entity.Id).ToHashSet();
        var requests = tracker.Entries<AccessRequest>().Select(entry => entry.Entity).ToDictionary(request => request.Id);
        foreach (var step in recorded)
        {
            if (!announced.Contains(step.Id)
                && requests.TryGetValue(step.RequestId, out var request)
                && Notification.Of(request, step) is { } notification)
            {
                context.Add(notification);
            }
        }

        if (policies.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var actorId = actor.Id;
        var pending = tracker.Entries<Notification>()
            .Where(entry => entry.State == EntityState.Added && entry.Entity.Type == NotificationType.PolicyChanged)
            .Select(entry => (entry.Entity.EnvironmentKind, entry.Entity.DatabaseId))
            .ToHashSet();
        foreach (var (policy, state) in policies)
        {
            var notification = policy switch
            {
                KindPolicy kind when state == EntityState.Deleted => Notification.KindPolicyChanged(kind.Kind, ApprovalPolicy.DefaultFor(kind.Kind), actorId, now),
                KindPolicy kind => Notification.KindPolicyChanged(kind.Kind, kind.Policy, actorId, now),
                DatabasePolicy database => Notification.DatabasePolicyChanged(database.DatabaseId, state == EntityState.Deleted ? null : database.Policy, actorId, now),
                _ => throw new InvalidOperationException($"Unknown stored policy {policy.GetType().Name}."),
            };
            if (pending.Add((notification.EnvironmentKind, notification.DatabaseId)))
            {
                context.Add(notification);
            }
        }
    }
}
