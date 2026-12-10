using System.Text.Json.Serialization;

namespace Grant.Access.Domain;

/// <summary>What changed the policy in force that a <c>policy.changed</c> notification announces.</summary>
public enum PolicyChangeCause
{
    /// <summary>A policy itself: an environment kind's changed, or a database's own was given, changed or removed.</summary>
    [JsonStringEnumMemberName("policy")]
    Policy = 1,

    /// <summary>
    /// An environment changed kind: its databases without a policy of their own follow the new
    /// kind's policy.
    /// </summary>
    [JsonStringEnumMemberName("environment-reclassified")]
    EnvironmentReclassified = 2,

    /// <summary>
    /// A database without a policy of its own moved to an environment of another kind: it follows
    /// that kind's policy.
    /// </summary>
    [JsonStringEnumMemberName("database-moved")]
    DatabaseMoved = 3,
}
