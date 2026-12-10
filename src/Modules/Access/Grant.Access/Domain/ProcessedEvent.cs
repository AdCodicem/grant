namespace Grant.Access.Domain;

/// <summary>
/// An integration event of another module that Access already reacted to, written in the
/// transaction of its reaction: the relay delivers an event at least once, and Access drops a
/// second delivery by the event's identifier (ADR 5).
/// </summary>
public sealed class ProcessedEvent
{
    /// <summary>For EF Core.</summary>
    private ProcessedEvent()
    {
        Type = string.Empty;
    }

    private ProcessedEvent(Guid id, string type, DateTimeOffset processedAt)
    {
        Id = id;
        Type = type;
        ProcessedAt = processedAt;
    }

    /// <summary>The event's identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>The event's stable name, such as <c>inventory.database.moved</c>.</summary>
    public string Type { get; private set; }

    /// <summary>When Access reacted to it.</summary>
    public DateTimeOffset ProcessedAt { get; private set; }

    /// <summary>The marker that the event <paramref name="id"/>, named <paramref name="type"/>, was handled at <paramref name="at"/>.</summary>
    public static ProcessedEvent Of(Guid id, string type, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        return new ProcessedEvent(id, type, at);
    }
}
