using System.Text.Json.Serialization;

namespace Grant.Access.Domain;

/// <summary>Where a request stands.</summary>
public enum RequestStatus
{
    /// <summary>Waiting for its approvals.</summary>
    [JsonStringEnumMemberName("pending")]
    Pending = 1,

    /// <summary>Approved, by its approvers or by its policy: it is a grant.</summary>
    [JsonStringEnumMemberName("approved")]
    Approved = 2,

    /// <summary>Refused by an owner.</summary>
    [JsonStringEnumMemberName("refused")]
    Refused = 3,

    /// <summary>Withdrawn by its requester before a decision.</summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled = 4,

    /// <summary>Decided by no one in time.</summary>
    [JsonStringEnumMemberName("lapsed")]
    Lapsed = 5,
}
