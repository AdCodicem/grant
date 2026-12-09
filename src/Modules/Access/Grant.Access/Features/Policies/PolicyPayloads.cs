using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Grant.Access.Domain;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.Access.Features.Policies;

/// <summary>When a policy approves a request alone, as it crosses the wire.</summary>
/// <param name="UpTo">The widest profile it approves alone.</param>
/// <param name="MaxDuration">The longest duration it approves alone.</param>
public sealed record AutoApprovalPayload(AccessProfile UpTo, AccessDuration MaxDuration)
{
    /// <summary>The payload of <paramref name="autoApproval"/>, or <see langword="null"/>.</summary>
    public static AutoApprovalPayload? From(AutoApproval? autoApproval)
        => autoApproval is null ? null : new(autoApproval.UpTo, autoApproval.MaxDuration);
}

/// <summary>The body of a policy change.</summary>
/// <param name="Approvals">How many distinct owners, none of them the requester, approve a request: 1 or 2.</param>
/// <param name="MaxDuration">The longest duration a request may ask for.</param>
/// <param name="AutoApproval">When the policy approves a request alone, or <see langword="null"/> for never.</param>
public sealed record PolicyPayload(RequiredApprovals Approvals, AccessDuration MaxDuration, AutoApprovalPayload? AutoApproval)
{
    /// <summary>The policy, or a validation problem when the auto-approval reaches past the longest duration.</summary>
    internal bool TryToPolicy([NotNullWhen(true)] out ApprovalPolicy? policy, [NotNullWhen(false)] out ValidationProblem? problem)
    {
        if (AutoApproval is { } auto && auto.MaxDuration > MaxDuration)
        {
            policy = null;
            problem = TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["autoApproval.maxDuration"] = ["A policy approves alone no longer than its longest duration."] });
            return false;
        }

        policy = ApprovalPolicy.Create(Approvals, MaxDuration, AutoApproval is { } a ? new AutoApproval(a.UpTo, a.MaxDuration) : null);
        problem = null;
        return true;
    }
}

/// <summary>Where a database's policy comes from.</summary>
public enum PolicySource
{
    /// <summary>The database follows its environment kind's policy.</summary>
    [JsonStringEnumMemberName("environment-kind")]
    EnvironmentKind = 1,

    /// <summary>The database has its own policy.</summary>
    [JsonStringEnumMemberName("database")]
    Database = 2,
}

/// <summary>An environment kind's policy.</summary>
/// <param name="Kind">The environment kind.</param>
/// <param name="Approvals">How many distinct owners approve a request.</param>
/// <param name="MaxDuration">The longest duration a request may ask for.</param>
/// <param name="AutoApproval">When the policy approves a request alone, or <see langword="null"/> for never.</param>
/// <param name="IsDefault">Whether it is Grant's default, never changed.</param>
/// <param name="Version">Its version, to send back in <c>If-Match</c>; <see langword="null"/> while it is the default.</param>
/// <param name="ModifiedBy">Who changed it last, or <see langword="null"/> while it is the default.</param>
/// <param name="ModifiedAt">When it was changed last, or <see langword="null"/> while it is the default.</param>
public sealed record KindPolicyResponse(
    EnvironmentKind Kind,
    RequiredApprovals Approvals,
    AccessDuration MaxDuration,
    AutoApprovalPayload? AutoApproval,
    bool IsDefault,
    ResourceVersion? Version,
    UserId? ModifiedBy,
    DateTimeOffset? ModifiedAt)
{
    internal static KindPolicyResponse Default(EnvironmentKind kind)
    {
        var policy = ApprovalPolicy.DefaultFor(kind);
        return new(kind, policy.Approvals, policy.MaxDuration, AutoApprovalPayload.From(policy.AutoApproval), IsDefault: true, Version: null, ModifiedBy: null, ModifiedAt: null);
    }

    internal static KindPolicyResponse Stored(KindPolicy stored, ResourceVersion version)
    {
        var policy = stored.Policy;
        return new(stored.Kind, policy.Approvals, policy.MaxDuration, AutoApprovalPayload.From(policy.AutoApproval), IsDefault: false, version, stored.ModifiedBy, stored.ModifiedAt);
    }
}

/// <summary>The policy that decides a database's requests.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="EnvironmentKind">The kind of its environment.</param>
/// <param name="Source">Whether the policy is the database's own or its kind's.</param>
/// <param name="Approvals">How many distinct owners approve a request.</param>
/// <param name="MaxDuration">The longest duration a request may ask for.</param>
/// <param name="AutoApproval">When the policy approves a request alone, or <see langword="null"/> for never.</param>
/// <param name="Version">The version of the database's own policy, to send back in <c>If-Match</c>; <see langword="null"/> when it has none.</param>
/// <param name="ModifiedBy">Who changed the database's own policy last, or <see langword="null"/>.</param>
/// <param name="ModifiedAt">When the database's own policy was changed last, or <see langword="null"/>.</param>
public sealed record DatabasePolicyResponse(
    DatabaseId DatabaseId,
    EnvironmentKind EnvironmentKind,
    PolicySource Source,
    RequiredApprovals Approvals,
    AccessDuration MaxDuration,
    AutoApprovalPayload? AutoApproval,
    ResourceVersion? Version,
    UserId? ModifiedBy,
    DateTimeOffset? ModifiedAt);
