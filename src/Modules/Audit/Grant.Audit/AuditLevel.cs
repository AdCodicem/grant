using System.Text.Json.Serialization;

namespace Grant.Audit;

/// <summary>How much the audit trail records, as the operator sets it in <c>Audit:Level</c>.</summary>
public enum AuditLevel
{
    /// <summary>
    /// The floor: every change, security event and use of the privileged credential, and every read
    /// of the audit trail itself. No setting records less.
    /// </summary>
    [JsonStringEnumMemberName("changes")]
    Changes,

    /// <summary>Everything <see cref="Changes"/> records, plus every other read of the API.</summary>
    [JsonStringEnumMemberName("reads")]
    Reads,
}
