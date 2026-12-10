using Grant.Access.Contracts;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;

namespace Grant.Access.Domain;

/// <summary>
/// An approval policy as stored: its columns, and who changed it last. A kind's policy and a
/// database's own policy share them. Each change raises its integration event.
/// </summary>
public abstract class StoredPolicy : IAuditable, IPublishesEvents
{
    private readonly PendingEvents _events = new();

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
    /// <param name="policy">The policy from now on.</param>
    /// <param name="actor">Who replaces it.</param>
    /// <param name="now">When.</param>
    public void Change(ApprovalPolicy policy, UserId actor, DateTimeOffset now)
    {
        Apply(policy);
        _events.Raise(Changed(replaced: true, actor, now));
    }

    /// <inheritdoc />
    public IReadOnlyList<IntegrationEvent> DequeueEvents() => _events.Dequeue();

    /// <summary>The event of the policy given, or replaced when <paramref name="replaced"/>.</summary>
    private protected abstract IntegrationEvent Changed(bool replaced, UserId actor, DateTimeOffset now);

    private protected void Raise(IntegrationEvent integrationEvent) => _events.Raise(integrationEvent);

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

    /// <summary>Gives <paramref name="kind"/> its own policy, in place of its default.</summary>
    /// <param name="kind">The environment kind.</param>
    /// <param name="policy">Its policy from now on.</param>
    /// <param name="actor">Who gives it.</param>
    /// <param name="now">When.</param>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unknown.</exception>
    public static KindPolicy Define(EnvironmentKind kind, ApprovalPolicy policy, UserId actor, DateTimeOffset now)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown environment kind.");
        }

        var defined = new KindPolicy(kind, policy);
        defined.Raise(defined.Changed(replaced: false, actor, now));
        return defined;
    }

    /// <inheritdoc />
    private protected override IntegrationEvent Changed(bool replaced, UserId actor, DateTimeOffset now)
        => new KindPolicyChanged(Kind, Policy.ToTerms()) { Id = Guid.CreateVersion7(now), Actor = actor, OccurredAt = now };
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

    /// <summary>Gives a database its own policy, in place of its kind's.</summary>
    /// <param name="databaseId">The database.</param>
    /// <param name="policy">Its policy from now on.</param>
    /// <param name="actor">Who gives it.</param>
    /// <param name="now">When.</param>
    public static DatabasePolicy Define(DatabaseId databaseId, ApprovalPolicy policy, UserId actor, DateTimeOffset now)
    {
        var defined = new DatabasePolicy(databaseId, policy);
        defined.Raise(defined.Changed(replaced: false, actor, now));
        return defined;
    }

    /// <summary>Records its removal: the database follows its kind's policy again once the caller deletes it.</summary>
    /// <param name="actor">Who removes it.</param>
    /// <param name="now">When.</param>
    public void Remove(UserId actor, DateTimeOffset now)
        => Raise(new DatabasePolicyRemoved(DatabaseId, Policy.ToTerms()) { Id = Guid.CreateVersion7(now), Actor = actor, OccurredAt = now });

    /// <inheritdoc />
    private protected override IntegrationEvent Changed(bool replaced, UserId actor, DateTimeOffset now)
        => new DatabasePolicyChanged(DatabaseId, Policy.ToTerms(), replaced) { Id = Guid.CreateVersion7(now), Actor = actor, OccurredAt = now };
}
