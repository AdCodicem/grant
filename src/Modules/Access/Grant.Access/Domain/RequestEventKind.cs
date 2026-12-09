using System.Text.Json.Serialization;

namespace Grant.Access.Domain;

/// <summary>What happened to a request, in its history.</summary>
public enum RequestEventKind
{
    /// <summary>The requester submitted it.</summary>
    [JsonStringEnumMemberName("submitted")]
    Submitted = 1,

    /// <summary>An owner approved it; the request may need another approval.</summary>
    [JsonStringEnumMemberName("approved")]
    Approved = 2,

    /// <summary>Its policy approved it alone, at submission.</summary>
    [JsonStringEnumMemberName("approved-by-policy")]
    ApprovedByPolicy = 3,

    /// <summary>An owner refused it.</summary>
    [JsonStringEnumMemberName("refused")]
    Refused = 4,

    /// <summary>Its requester cancelled it.</summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled = 5,

    /// <summary>No one decided it in time.</summary>
    [JsonStringEnumMemberName("lapsed")]
    Lapsed = 6,

    /// <summary>Its grant reached its end.</summary>
    [JsonStringEnumMemberName("expired")]
    Expired = 7,

    /// <summary>Its requester gave its grant up.</summary>
    [JsonStringEnumMemberName("relinquished")]
    Relinquished = 8,

    /// <summary>An owner or an inventory administrator revoked its grant.</summary>
    [JsonStringEnumMemberName("revoked")]
    Revoked = 9,
}
