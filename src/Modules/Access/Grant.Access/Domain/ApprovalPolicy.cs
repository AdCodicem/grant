using Grant.Access.Contracts;
using Grant.Inventory.Contracts;

namespace Grant.Access.Domain;

/// <summary>When a policy approves a request alone: up to a profile and a duration.</summary>
/// <param name="UpTo">The widest profile the policy approves alone.</param>
/// <param name="MaxDuration">The longest duration it approves alone.</param>
public sealed record AutoApproval(AccessProfile UpTo, AccessDuration MaxDuration)
{
    /// <summary>Whether the policy approves <paramref name="profile"/> for <paramref name="duration"/> alone.</summary>
    public bool Covers(AccessProfile profile, AccessDuration duration) => profile <= UpTo && duration <= MaxDuration;
}

/// <summary>
/// How a request is decided: how many owners approve it, the longest duration it may ask for, and
/// when the policy approves it alone, if ever.
/// </summary>
public sealed record ApprovalPolicy
{
    private ApprovalPolicy(RequiredApprovals approvals, AccessDuration maxDuration, AutoApproval? autoApproval)
    {
        Approvals = approvals;
        MaxDuration = maxDuration;
        AutoApproval = autoApproval;
    }

    /// <summary>How many distinct owners, none of them the requester, approve a request.</summary>
    public RequiredApprovals Approvals { get; }

    /// <summary>The longest duration a request may ask for.</summary>
    public AccessDuration MaxDuration { get; }

    /// <summary>When the policy approves a request alone; <see langword="null"/> for never.</summary>
    public AutoApproval? AutoApproval { get; }

    /// <summary>A policy.</summary>
    /// <exception cref="ArgumentException">The auto-approval reaches past the longest duration, or names an unknown profile.</exception>
    public static ApprovalPolicy Create(RequiredApprovals approvals, AccessDuration maxDuration, AutoApproval? autoApproval)
    {
        if (autoApproval is not null)
        {
            if (!Enum.IsDefined(autoApproval.UpTo))
            {
                throw new ArgumentException($"Unknown access profile {autoApproval.UpTo}.", nameof(autoApproval));
            }

            if (autoApproval.MaxDuration > maxDuration)
            {
                throw new ArgumentException("A policy approves alone no longer than its longest duration.", nameof(autoApproval));
            }
        }

        return new ApprovalPolicy(approvals, maxDuration, autoApproval);
    }

    /// <summary>The policy of an environment kind until an inventory administrator changes it.</summary>
    public static ApprovalPolicy DefaultFor(EnvironmentKind kind) => kind switch
    {
        EnvironmentKind.Production => Create(RequiredApprovals.Create(1), AccessDuration.Create(TimeSpan.FromHours(8)), autoApproval: null),
        EnvironmentKind.NonProduction => Create(
            RequiredApprovals.Create(1),
            AccessDuration.Create(TimeSpan.FromDays(7)),
            new AutoApproval(AccessProfile.Read, AccessDuration.Create(TimeSpan.FromDays(1)))),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown environment kind."),
    };

    /// <summary>Whether the policy approves <paramref name="profile"/> for <paramref name="duration"/> alone.</summary>
    public bool ApprovesAlone(AccessProfile profile, AccessDuration duration) => AutoApproval?.Covers(profile, duration) ?? false;

    /// <summary>
    /// The policy as it judges the request of someone who may change it: the same approvals and
    /// longest duration, never alone, since no one approves their own request.
    /// </summary>
    public ApprovalPolicy WithoutAutoApproval() => AutoApproval is null ? this : new(Approvals, MaxDuration, autoApproval: null);

    /// <summary>The policy as an integration event carries it.</summary>
    public PolicyTerms ToTerms()
        => new(Approvals.Value, MaxDuration.Value, AutoApproval is { } auto ? new AutoApprovalTerms(auto.UpTo, auto.MaxDuration.Value) : null);
}
