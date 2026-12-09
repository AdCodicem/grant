using System.Text.Json.Serialization;

namespace Grant.Access.Domain;

/// <summary>Where the grant of an approved request stands.</summary>
public enum GrantState
{
    /// <summary>Approved, its window not started yet.</summary>
    [JsonStringEnumMemberName("scheduled")]
    Scheduled = 1,

    /// <summary>Inside its window.</summary>
    [JsonStringEnumMemberName("active")]
    Active = 2,

    /// <summary>Past its window.</summary>
    [JsonStringEnumMemberName("expired")]
    Expired = 3,

    /// <summary>Given up by its requester before its end.</summary>
    [JsonStringEnumMemberName("relinquished")]
    Relinquished = 4,

    /// <summary>Ended by an owner or an inventory administrator before its end.</summary>
    [JsonStringEnumMemberName("revoked")]
    Revoked = 5,
}
