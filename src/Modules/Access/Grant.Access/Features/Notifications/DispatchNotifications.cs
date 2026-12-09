using Grant.Access.Domain;
using Grant.Access.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Access.Features.Notifications;

/// <summary>
/// Sends what the outbox holds: turns new notifications into deliveries, sends the deliveries that
/// are due, and forgets the notifications fully sent long enough ago. Safe with several replicas:
/// a notification is expanded and a delivery leased against its row version, so a replica that
/// comes second skips it.
/// </summary>
/// <param name="BatchSize">The most notifications expanded, and deliveries attempted, in one run.</param>
public sealed record DispatchNotifications(int BatchSize = 50) : ICommand<DispatchResult>;

/// <summary>What a dispatch run did.</summary>
/// <param name="Expanded">Notifications turned into deliveries.</param>
/// <param name="Sent">Deliveries sent.</param>
/// <param name="Failed">Deliveries that failed this time, to retry or given up.</param>
public sealed record DispatchResult(int Expanded, int Sent, int Failed);

/// <summary>Handles <see cref="DispatchNotifications"/>.</summary>
public sealed partial class DispatchNotificationsHandler : ICommandHandler<DispatchNotifications, DispatchResult>
{
    /// <summary>How long a replica holds a delivery for one attempt: longer than the senders' timeouts.</summary>
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    private readonly AccessDbContext _db;
    private readonly NotificationExpander _expander;
    private readonly WebhookSender _webhooks;
    private readonly SmtpEmailSender _email;
    private readonly NotificationOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<DispatchNotificationsHandler> _logger;

    /// <summary>Creates the handler.</summary>
    public DispatchNotificationsHandler(
        AccessDbContext db,
        NotificationExpander expander,
        WebhookSender webhooks,
        SmtpEmailSender email,
        IOptions<NotificationOptions> options,
        TimeProvider clock,
        ILogger<DispatchNotificationsHandler> logger)
    {
        _db = db;
        _expander = expander;
        _webhooks = webhooks;
        _email = email;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    public async ValueTask<DispatchResult> Handle(DispatchNotifications command, CancellationToken cancellationToken)
    {
        var expanded = await ExpandAsync(command.BatchSize, cancellationToken);
        var (sent, failed) = await DeliverAsync(command.BatchSize, cancellationToken);
        await ForgetAsync(cancellationToken);
        return new DispatchResult(expanded, sent, failed);
    }

    private async Task<int> ExpandAsync(int batchSize, CancellationToken cancellationToken)
    {
        var ids = await _db.Notifications.AsNoTracking()
            .Where(notification => notification.ExpandedAt == null)
            .OrderBy(notification => notification.OccurredAt)
            .Select(notification => notification.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        var expanded = 0;
        foreach (var id in ids)
        {
            try
            {
                if (await _db.Notifications.FirstOrDefaultAsync(notification => notification.Id == id && notification.ExpandedAt == null, cancellationToken) is not { } notification)
                {
                    continue;
                }

                _db.Deliveries.AddRange(await _expander.ExpandAsync(notification, cancellationToken));
                notification.MarkExpanded(_clock.GetUtcNow());
                await _db.SaveChangesAsync(cancellationToken);
                expanded++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another replica expanded it first.
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }

        return expanded;
    }

    private async Task<(int Sent, int Failed)> DeliverAsync(int batchSize, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var ids = await _db.Deliveries.AsNoTracking()
            .Where(delivery => delivery.SentAt == null && delivery.AbandonedAt == null && delivery.NextAttemptAt <= now
                && (delivery.LeaseUntil == null || delivery.LeaseUntil <= now))
            .OrderBy(delivery => delivery.NextAttemptAt)
            .Select(delivery => delivery.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        var (sent, failed) = (0, 0);
        foreach (var id in ids)
        {
            try
            {
                if (await LeaseAsync(id, cancellationToken) is not { } delivery)
                {
                    continue;
                }

                if (await AttemptAsync(delivery, cancellationToken))
                {
                    sent++;
                }
                else
                {
                    failed++;
                }

                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another replica leased it after this one's lease ran out: it may send it again,
                // as at-least-once delivery allows.
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }

        return (sent, failed);
    }

    /// <summary>The delivery, held for this replica; <see langword="null"/> when another holds it or sent it.</summary>
    private async Task<Delivery?> LeaseAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        if (await _db.Deliveries.FirstOrDefaultAsync(delivery => delivery.Id == id, cancellationToken) is not { } delivery
            || !delivery.TryLease(now, now + Lease))
        {
            return null;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return delivery;
    }

    /// <summary>Sends the delivery once; records the outcome on it, for the caller to save.</summary>
    private async Task<bool> AttemptAsync(Delivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            switch (delivery.Channel)
            {
                case NotificationChannel.Webhook:
                    await _webhooks.SendAsync(delivery.NotificationId, delivery.Body, cancellationToken);
                    break;
                case NotificationChannel.Email when delivery.Recipient is { } recipient && delivery.Subject is { } subject:
                    await _email.SendAsync(recipient, subject, delivery.Body, cancellationToken);
                    break;
                default:
                    throw new InvalidOperationException($"A delivery by {delivery.Channel} misses its recipient.");
            }

            delivery.Succeed(_clock.GetUtcNow());
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            delivery.Fail(_clock.GetUtcNow(), $"{exception.GetType().Name}: {exception.Message}", _options.MaxAttempts);
            if (delivery.AbandonedAt is null)
            {
                LogAttemptFailed(exception, delivery.Id, delivery.Channel, delivery.Attempts, delivery.NextAttemptAt);
            }
            else
            {
                LogDeliveryAbandoned(exception, delivery.Id, delivery.Channel, delivery.Attempts);
            }

            return false;
        }
    }

    /// <summary>Deletes the notifications expanded before the retention period whose deliveries are all sent or given up.</summary>
    private async Task ForgetAsync(CancellationToken cancellationToken)
    {
        var before = _clock.GetUtcNow() - _options.Retention;
        await _db.Notifications
            .Where(notification => notification.ExpandedAt != null && notification.ExpandedAt < before
                && !_db.Deliveries.Any(delivery => delivery.NotificationId == notification.Id && delivery.SentAt == null && delivery.AbandonedAt == null))
            .ExecuteDeleteAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivery {DeliveryId} by {Channel} failed at attempt {Attempts}; the next attempt is due at {NextAttemptAt}.")]
    private partial void LogAttemptFailed(Exception exception, Guid deliveryId, NotificationChannel channel, int attempts, DateTimeOffset nextAttemptAt);

    [LoggerMessage(Level = LogLevel.Error, Message = "Delivery {DeliveryId} by {Channel} failed at attempt {Attempts}, its last: it is given up.")]
    private partial void LogDeliveryAbandoned(Exception exception, Guid deliveryId, NotificationChannel channel, int attempts);
}

/// <summary>Runs <see cref="DispatchNotifications"/> every <see cref="NotificationOptions.DispatchInterval"/>, unless switched off.</summary>
internal sealed partial class NotificationDispatcher(
    IServiceScopeFactory scopes,
    IOptions<NotificationOptions> options,
    TimeProvider clock,
    ILogger<NotificationDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.DispatchEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.DispatchInterval, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new DispatchNotifications(), stoppingToken);
                if (result.Sent + result.Failed > 0)
                {
                    LogDispatched(result.Sent, result.Failed);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The next run retries: the outbox keeps everything not sent yet.
                LogDispatchFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sent {Sent} notification messages; {Failed} failed and wait for a retry or were given up.")]
    private partial void LogDispatched(int sent, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The dispatch of notifications failed; the next run retries.")]
    private partial void LogDispatchFailed(Exception exception);
}
