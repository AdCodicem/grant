using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Grant.SharedKernel.Messaging;

/// <summary>
/// Reports the relay of <typeparamref name="TContext"/>'s outbox degraded when an event has
/// waited longer than <see cref="OutboxOptions.StuckAfter"/>: a subscriber fails, or no replica
/// relays. Events are never given up, so a stuck one shows here instead of being lost.
/// </summary>
public sealed class OutboxHealthCheck<TContext>(TContext db, IOptions<OutboxOptions> options, TimeProvider clock) : IHealthCheck
    where TContext : DbContext
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var before = clock.GetUtcNow() - options.Value.StuckAfter;
        var oldest = await db.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.RelayedAt == null)
            .OrderBy(message => message.Position)
            .Select(message => new { message.Type, message.OccurredAt, message.Attempts, message.LastError })
            .FirstOrDefaultAsync(cancellationToken);
        return oldest is not null && oldest.OccurredAt < before
            ? HealthCheckResult.Degraded($"The event {oldest.Type} of {oldest.OccurredAt:O} waits after {oldest.Attempts} attempts: {oldest.LastError}")
            : HealthCheckResult.Healthy();
    }
}
