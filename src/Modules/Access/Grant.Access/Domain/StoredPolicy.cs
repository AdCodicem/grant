using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;

namespace Grant.Access.Domain;

/// <summary>
/// An approval policy as stored: its columns, and who changed it last. A kind's policy and a
/// database's own policy share them.
/// </summary>
public abstract class StoredPolicy : IAuditable
{
    /// <summary>For EF Core.</summary>
    private protected StoredPolicy()
    {
    }

    private protected StoredPolicy(ApprovalPolicy policy) => Apply(policy);

    /// <summary>How many distinct owners approve a request.</summary>
    public RequiredApprovals Approvals { get; private set; }

    /// <summary>The longest duration a request may ask for.</summary>
    public AccessDuration MaxDuration { get; private set; }

    /// <summary>The widest profile the policy approves alone, or <see langword="null"/> for never.</summary>
    public AccessProfile? AutoApprovalUpTo { get; private set; }

    /// <summary>The longest duration the policy approves alone, or <see langword="null"/> for never.</summary>
    public AccessDuration? AutoApprovalMaxDuration { get; private set; }

    /// <summary>The policy.</summary>
    public ApprovalPolicy Policy => ApprovalPolicy.Create(
        Approvals,
        MaxDuration,
        AutoApprovalUpTo is { } upTo && AutoApprovalMaxDuration is { } maxDuration ? new AutoApproval(upTo, maxDuration) : null);

    /// <inheritdoc />
    public UserId CreatedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public UserId ModifiedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset ModifiedAt { get; private set; }

    /// <summary>Replaces the policy.</summary>
    public void Change(ApprovalPolicy policy) => Apply(policy);

    private void Apply(ApprovalPolicy policy)
    {
        Approvals = policy.Approvals;
        MaxDuration = policy.MaxDuration;
        AutoApprovalUpTo = policy.AutoApproval?.UpTo;
        AutoApprovalMaxDuration = policy.AutoApproval?.MaxDuration;
    }
}

/// <summary>The policy an inventory administrator gave an environment kind, in place of its default.</summary>
public sealed class KindPolicy : StoredPolicy
{
    private KindPolicy(EnvironmentKind kind, ApprovalPolicy policy)
        : base(policy) => Kind = kind;

    // For EF Core.
    private KindPolicy()
    {
    }

    /// <summary>The environment kind the policy applies to.</summary>
    public EnvironmentKind Kind { get; private set; }

    /// <summary>Gives <paramref name="kind"/> its own policy.</summary>
    public static KindPolicy Define(EnvironmentKind kind, ApprovalPolicy policy)
        => Enum.IsDefined(kind) ? new KindPolicy(kind, policy) : throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown environment kind.");
}

/// <summary>A database's own policy, given by its owners or an inventory administrator in place of its kind's.</summary>
public sealed class DatabasePolicy : StoredPolicy
{
    private DatabasePolicy(DatabaseId databaseId, ApprovalPolicy policy)
        : base(policy) => DatabaseId = databaseId;

    // For EF Core.
    private DatabasePolicy()
    {
    }

    /// <summary>The database the policy applies to.</summary>
    public DatabaseId DatabaseId { get; private set; }

    /// <summary>Gives a database its own policy.</summary>
    public static DatabasePolicy Define(DatabaseId databaseId, ApprovalPolicy policy) => new(databaseId, policy);
}
