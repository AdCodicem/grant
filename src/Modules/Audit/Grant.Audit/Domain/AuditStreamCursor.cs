namespace Grant.Audit.Domain;

/// <summary>
/// How far a stream to a SIEM has gone: the sequence number of the last record it sent. One row
/// per stream, moved forward only, so a collector that is down delays its own stream alone.
/// </summary>
public sealed class AuditStreamCursor
{
    /// <summary>For EF Core.</summary>
    private AuditStreamCursor()
    {
        Stream = string.Empty;
    }

    /// <summary>The stream's name: <c>webhook</c> or <c>syslog</c>.</summary>
    public string Stream { get; private set; }

    /// <summary>The sequence number of the last record the stream sent.</summary>
    public long Sequence { get; private set; }

    /// <summary>When the stream last sent a record.</summary>
    public DateTimeOffset SentAt { get; private set; }
}
