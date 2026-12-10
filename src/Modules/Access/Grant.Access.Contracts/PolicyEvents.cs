using System.Reflection;
using System.Text.Json.Serialization;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;

namespace Grant.Access.Contracts;

/// <summary>When a policy approves a request alone, as an event carries it.</summary>
/// <param name="UpTo">The widest profile it approves alone.</param>
/// <param name="MaxDuration">The longest duration it approves alone.</param>
public sealed record AutoApprovalTerms(AccessProfile UpTo, TimeSpan MaxDuration);

/// <summary>An approval policy, as an event carries it.</summary>
/// <param name="Approvals">How many distinct owners, none of them the requester, approve a request.</param>
/// <param name="MaxDuration">The longest duration a request may ask for.</param>
/// <param name="AutoApproval">When the policy approves a request alone, or <see langword="null"/> for never.</param>
public sealed record PolicyTerms(int Approvals, TimeSpan MaxDuration, AutoApprovalTerms? AutoApproval);

/// <summary>An inventory administrator gave an environment kind a new policy.</summary>
/// <param name="Kind">The environment kind.</param>
/// <param name="Policy">Its policy from now on.</param>
[IntegrationEvent("access.kind-policy.changed")]
public sealed record KindPolicyChanged(EnvironmentKind Kind, PolicyTerms Policy) : IntegrationEvent
{
    /// <inheritdoc />
    [JsonIgnore]
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.EnvironmentKind, WireName(Kind))];

    // The kind as it crosses the wire, such as non-production.
    private static string WireName(EnvironmentKind kind)
        => typeof(EnvironmentKind).GetField(kind.ToString())?.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? kind.ToString();
}

/// <summary>A database was given its own policy, or its own policy was replaced.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="Policy">Its policy from now on.</param>
/// <param name="Replaced">Whether it replaced an own policy; <see langword="false"/> when the database followed its kind's.</param>
[IntegrationEvent("access.database-policy.changed")]
public sealed record DatabasePolicyChanged(DatabaseId DatabaseId, PolicyTerms Policy, bool Replaced) : IntegrationEvent
{
    /// <inheritdoc />
    [JsonIgnore]
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.Database, DatabaseId.ToString())];
}

/// <summary>A database's own policy was removed: it follows its environment kind's again.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="Policy">The policy removed.</param>
[IntegrationEvent("access.database-policy.removed")]
public sealed record DatabasePolicyRemoved(DatabaseId DatabaseId, PolicyTerms Policy) : IntegrationEvent
{
    /// <inheritdoc />
    [JsonIgnore]
    public override IReadOnlyList<AuditTarget> Targets => [new(AuditTarget.Database, DatabaseId.ToString())];
}
