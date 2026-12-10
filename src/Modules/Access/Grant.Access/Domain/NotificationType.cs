using System.Text.Json.Serialization;

namespace Grant.Access.Domain;

/// <summary>What a notification announces: the <c>type</c> of its webhook message.</summary>
public enum NotificationType
{
    /// <summary>A request was submitted and waits for its approvals.</summary>
    [JsonStringEnumMemberName("request.submitted")]
    RequestSubmitted = 1,

    /// <summary>A request was approved, by its last approval or by its policy alone.</summary>
    [JsonStringEnumMemberName("request.approved")]
    RequestApproved = 2,

    /// <summary>An owner refused a request.</summary>
    [JsonStringEnumMemberName("request.refused")]
    RequestRefused = 3,

    /// <summary>Its requester cancelled a request.</summary>
    [JsonStringEnumMemberName("request.cancelled")]
    RequestCancelled = 4,

    /// <summary>No one decided a request in time.</summary>
    [JsonStringEnumMemberName("request.lapsed")]
    RequestLapsed = 5,

    /// <summary>A grant reached its end.</summary>
    [JsonStringEnumMemberName("grant.expired")]
    GrantExpired = 6,

    /// <summary>Its requester gave a grant up.</summary>
    [JsonStringEnumMemberName("grant.relinquished")]
    GrantRelinquished = 7,

    /// <summary>An owner or an inventory administrator revoked a grant.</summary>
    [JsonStringEnumMemberName("grant.revoked")]
    GrantRevoked = 8,

    /// <summary>
    /// The policy in force changed: an environment kind's policy changed, a database's own was
    /// given, changed or removed, an environment was reclassified, or a database moved to an
    /// environment of another kind.
    /// </summary>
    [JsonStringEnumMemberName("policy.changed")]
    PolicyChanged = 9,
}
