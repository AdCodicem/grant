using System.ComponentModel.DataAnnotations;

namespace Grant.Audit;

/// <summary>How the audit trail is kept, in the <c>Audit</c> configuration section.</summary>
public sealed class AuditOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "Audit";

    /// <summary>How much is recorded: every read of the API too (<see cref="AuditLevel.Reads"/>) unless set.</summary>
    [EnumDataType(typeof(AuditLevel))]
    public AuditLevel Level { get; set; } = AuditLevel.Reads;

    /// <summary>How long a record is kept: 396 days (13 months) unless set, at least 90 days.</summary>
    [Range(typeof(TimeSpan), "90.00:00:00", "36500.00:00:00")]
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(396);

    /// <summary>Whether this replica purges records past retention; on unless set. Several replicas may.</summary>
    public bool PurgeEnabled { get; set; } = true;

    /// <summary>How often the purge runs: daily unless set.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "7.00:00:00")]
    public TimeSpan PurgeInterval { get; set; } = TimeSpan.FromDays(1);
}
