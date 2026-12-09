using System.ComponentModel.DataAnnotations;

namespace Grant.Access;

/// <summary>The Access module's settings, in the <c>Access</c> configuration section.</summary>
public sealed class AccessOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "Access";

    /// <summary>How long an immediate request waits for a decision before it lapses: 24 hours unless set.</summary>
    [Range(typeof(TimeSpan), "00:15:00", "30.00:00:00")]
    public TimeSpan PendingRequestLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Whether this replica records lapses and expiries in the background; on unless set.</summary>
    public bool SweepEnabled { get; set; } = true;

    /// <summary>How often the background sweep runs: every minute unless set.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "01:00:00")]
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromMinutes(1);
}
