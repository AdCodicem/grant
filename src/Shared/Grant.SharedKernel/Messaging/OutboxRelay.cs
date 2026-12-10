using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.SharedKernel.Messaging;

/// <summary>What one run of a relay did.</summary>
/// <param name="Relayed">Events every subscriber had.</param>
/// <param name="Failed">Whether an event failed; it waits for its retry, and holds the ones behind it.</param>
/// <param name="Skipped">Whether another replica was relaying this outbox: this run did nothing.</param>
public sealed record OutboxRelayResult(int Relayed, bool Failed, bool Skipped);

/// <summary>
/// Relays the outbox of <typeparamref name="TContext"/>'s module: hands each event, in the order
/// it was written, to every subscriber registered for its type or one of its base types, then
/// marks it relayed. One replica relays a module's outbox at a time, under a PostgreSQL advisory
/// lock held by the run's transaction, so subscribers hear a module's events in order. An event
/// that fails waits for its retry and holds the events behind it: it is never given up.
/// </summary>
/// <typeparam name="TContext">The module's context, which maps the outbox.</typeparam>
public sealed partial class OutboxRelay<TContext>(
    TContext db,
    IServiceScopeFactory scopes,
    IntegrationEventTypes types,
    IOptions<OutboxOptions> options,
    TimeProvider clock,
    ILogger<OutboxRelay<TContext>> logger)
    where TContext : DbContext
{
    private static readonly ConcurrentDictionary<Type, Func<object, IntegrationEvent, CancellationToken, ValueTask>> Invokers = new();

    private static readonly MethodInfo InvokeMethod = typeof(OutboxRelay<TContext>).GetMethod(nameof(Invoke), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>Relays the events that are due, up to the batch size.</summary>
    public async Task<OutboxRelayResult> RelayAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var key = LockKey(db.Model.GetDefaultSchema());
        var locked = await db.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({key}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!locked)
        {
            return new OutboxRelayResult(0, Failed: false, Skipped: true);
        }

        var now = clock.GetUtcNow();
        var batch = await db.Set<OutboxMessage>()
            .Where(message => message.RelayedAt == null)
            .OrderBy(message => message.Position)
            .Take(settings.BatchSize)
            .ToListAsync(cancellationToken);
        var (relayed, failed) = (0, false);
        foreach (var message in batch)
        {
            if (message.NextAttemptAt > now)
            {
                break;
            }

            try
            {
                await DispatchAsync(types.Deserialize(message.Type, message.Payload), cancellationToken);
                message.MarkRelayed(clock.GetUtcNow());
                relayed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                message.Fail(clock.GetUtcNow(), $"{exception.GetType().Name}: {exception.Message}");
                LogRelayFailed(exception, message.Type, message.Id, message.Attempts, message.NextAttemptAt);
                failed = true;
                break;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        var forgetBefore = now - settings.Retention;
        await db.Set<OutboxMessage>()
            .Where(message => message.RelayedAt != null && message.RelayedAt < forgetBefore)
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
        return new OutboxRelayResult(relayed, failed, Skipped: false);
    }

    /// <summary>The advisory lock that one replica holds while it relays the outbox of <paramref name="schema"/>.</summary>
    internal static long LockKey(string? schema)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"grant.outbox.{schema}"));
        return BitConverter.ToInt64(hash, 0);
    }

    private async Task DispatchAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        for (var type = integrationEvent.GetType(); type is not null && type.IsAssignableTo(typeof(IntegrationEvent)); type = type.BaseType)
        {
            var invoke = Invokers.GetOrAdd(type, static type => InvokeMethod.MakeGenericMethod(type).CreateDelegate<Func<object, IntegrationEvent, CancellationToken, ValueTask>>());
            foreach (var handler in scope.ServiceProvider.GetServices(typeof(IIntegrationEventSubscriber<>).MakeGenericType(type)))
            {
                if (handler is not null)
                {
                    await invoke(handler, integrationEvent, cancellationToken);
                }
            }
        }
    }

    private static ValueTask Invoke<TEvent>(object handler, IntegrationEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent
        => ((IIntegrationEventSubscriber<TEvent>)handler).HandleAsync((TEvent)integrationEvent, cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Relaying event {EventType} {EventId} failed at attempt {Attempts}; the next attempt is due at {NextAttemptAt}, and the events behind it wait.")]
    private partial void LogRelayFailed(Exception exception, string eventType, Guid eventId, int attempts, DateTimeOffset nextAttemptAt);
}
