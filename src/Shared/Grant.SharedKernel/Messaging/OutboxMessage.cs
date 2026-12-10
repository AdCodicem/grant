namespace Grant.SharedKernel.Messaging;

/// <summary>
/// A row of a module's outbox: an integration event written in the transaction of its change,
/// waiting for the relay to hand it to the subscribers.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>For EF Core.</summary>
    private OutboxMessage()
    {
        Type = string.Empty;
        Payload = string.Empty;
    }

    private OutboxMessage(Guid id, string type, string payload, DateTimeOffset occurredAt)
    {
        Id = id;
        Type = type;
        Payload = payload;
        OccurredAt = occurredAt;
        NextAttemptAt = occurredAt;
    }

    /// <summary>The row's place in the outbox: the relay hands events over in this order.</summary>
    public long Position { get; private set; }

    /// <summary>The event's identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>The event's stable name.</summary>
    public string Type { get; private set; }

    /// <summary>The event, as JSON.</summary>
    public string Payload { get; private set; }

    /// <summary>When the event happened.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>When every subscriber had it; <see langword="null"/> until then.</summary>
    public DateTimeOffset? RelayedAt { get; private set; }

    /// <summary>How many times the relay tried and failed to hand it over.</summary>
    public int Attempts { get; private set; }

    /// <summary>When the relay tries it next.</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>Why the last attempt failed.</summary>
    public string? LastError { get; private set; }

    /// <summary>The row that holds <paramref name="integrationEvent"/>.</summary>
    public static OutboxMessage Of(IntegrationEvent integrationEvent, IntegrationEventTypes types)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        ArgumentNullException.ThrowIfNull(types);
        return new OutboxMessage(
            integrationEvent.Id,
            types.NameOf(integrationEvent.GetType()),
            IntegrationEventTypes.Serialize(integrationEvent),
            integrationEvent.OccurredAt);
    }

    /// <summary>Records that every subscriber had the event.</summary>
    public void MarkRelayed(DateTimeOffset at)
    {
        RelayedAt = at;
        LastError = null;
    }

    /// <summary>
    /// Records a failed attempt: the next waits 30 seconds after the first failure, then four times
    /// longer each time, up to 4 hours. A row is never given up.
    /// </summary>
    public void Fail(DateTimeOffset at, string error)
    {
        Attempts++;
        LastError = error.Length <= 1000 ? error : error[..1000];
        NextAttemptAt = at + RetryDelay(Attempts);
    }

    /// <summary>The wait after the <paramref name="attempts"/>th failed attempt.</summary>
    public static TimeSpan RetryDelay(int attempts)
    {
        var max = TimeSpan.FromHours(4);
        var delay = TimeSpan.FromSeconds(30);
        for (var attempt = 1; attempt < attempts && delay < max; attempt++)
        {
            delay *= 4;
        }

        return delay < max ? delay : max;
    }
}
