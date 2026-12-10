using System.ComponentModel.DataAnnotations;

namespace Grant.SharedKernel.Messaging;

/// <summary>How the modules' outboxes are relayed, in the <c>Outbox</c> configuration section.</summary>
public sealed class OutboxOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "Outbox";

    /// <summary>Whether this replica relays the outboxes in the background; on unless set.</summary>
    public bool RelayEnabled { get; set; } = true;

    /// <summary>How often the relay looks for events: every second unless set.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:01:00")]
    public TimeSpan RelayInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How many events one run relays at most: 100 unless set.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 100;

    /// <summary>How long an event may wait before the readiness check reports the relay degraded: 5 minutes unless set.</summary>
    [Range(typeof(TimeSpan), "00:00:10", "1.00:00:00")]
    public TimeSpan StuckAfter { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How long a relayed event is kept: 7 days unless set.</summary>
    [Range(typeof(TimeSpan), "01:00:00", "365.00:00:00")]
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);
}
