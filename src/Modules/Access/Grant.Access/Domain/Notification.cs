using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;

namespace Grant.Access.Domain;

/// <summary>
/// An entry of the outbox: something that happened and that people or automations hear of. It is
/// written in the transaction of the change it announces; the dispatcher later turns it into
/// deliveries, one webhook message and one email per recipient, and sends them.
/// </summary>
public sealed class Notification
{
    /// <summary>For EF Core.</summary>
    private Notification()
    {
    }

    private Notification(Guid id, NotificationType type, DateTimeOffset occurredAt, UserId? actor)
    {
        Id = id;
        Type = type;
        OccurredAt = occurredAt;
        Actor = actor;
    }

    /// <summary>
    /// The notification's identifier, also its webhook message's: a request's notification keeps
    /// the identifier of the event it announces, so that the same event never makes two.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>What it announces.</summary>
    public NotificationType Type { get; private set; }

    /// <summary>When it happened.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Who did it; <see langword="null"/> when Grant did (a policy, a lapse, an expiry).</summary>
    public UserId? Actor { get; private set; }

    /// <summary>The request it concerns, for a request's or a grant's notification.</summary>
    public AccessRequestId? RequestId { get; private set; }

    /// <summary>What the actor said: a decision's comment or a revocation's reason.</summary>
    public DecisionComment? Comment { get; private set; }

    /// <summary>The database it concerns: a request's, the one whose own policy changed, or the one that moved.</summary>
    public DatabaseId? DatabaseId { get; private set; }

    /// <summary>
    /// The environment kind whose policy changed, for a kind's policy change; the kind whose policy
    /// a reclassified environment's or a moved database's follow from now on.
    /// </summary>
    public EnvironmentKind? EnvironmentKind { get; private set; }

    /// <summary>What changed the policy in force, for a policy change; <see langword="null"/> for a request's notification.</summary>
    public PolicyChangeCause? Cause { get; private set; }

    /// <summary>The environment reclassified, or the one a database moved to.</summary>
    public string? Environment { get; private set; }

    /// <summary>The environment a database moved from.</summary>
    public string? PreviousEnvironment { get; private set; }

    /// <summary>The kind of a reclassified environment, or of the environment a database moved from, before the change.</summary>
    public EnvironmentKind? PreviousEnvironmentKind { get; private set; }

    /// <summary>The changed policy's approvals; <see langword="null"/> when a database's own policy was removed.</summary>
    public RequiredApprovals? PolicyApprovals { get; private set; }

    /// <summary>The changed policy's longest duration.</summary>
    public AccessDuration? PolicyMaxDuration { get; private set; }

    /// <summary>The widest profile the changed policy approves alone.</summary>
    public AccessProfile? PolicyAutoApprovalUpTo { get; private set; }

    /// <summary>The longest duration the changed policy approves alone.</summary>
    public AccessDuration? PolicyAutoApprovalMaxDuration { get; private set; }

    /// <summary>When the dispatcher turned it into deliveries; <see langword="null"/> until then.</summary>
    public DateTimeOffset? ExpandedAt { get; private set; }

    /// <summary>
    /// The policy a policy change set, as it was then; <see langword="null"/> for a request's
    /// notification, or when a database's own policy was removed and it follows its kind's again.
    /// </summary>
    public ApprovalPolicy? Policy => PolicyApprovals is { } approvals && PolicyMaxDuration is { } maxDuration
        ? ApprovalPolicy.Create(
            approvals,
            maxDuration,
            PolicyAutoApprovalUpTo is { } upTo && PolicyAutoApprovalMaxDuration is { } autoMaxDuration ? new AutoApproval(upTo, autoMaxDuration) : null)
        : null;

    /// <summary>
    /// The notification of <paramref name="recorded"/>, an event of <paramref name="request"/> as
    /// it stands once saved; <see langword="null"/> when that event announces nothing: an approval
    /// that leaves the request waiting for another, or a submission its policy approved at once
    /// (the approval announces it).
    /// </summary>
    public static Notification? Of(AccessRequest request, RequestEvent recorded)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(recorded);
        if (TypeOf(request, recorded) is not { } type)
        {
            return null;
        }

        return new Notification(recorded.Id, type, recorded.At, recorded.Actor)
        {
            RequestId = request.Id,
            DatabaseId = request.DatabaseId,
            Comment = recorded.Comment,
        };
    }

    /// <summary>The notification that <paramref name="kind"/>'s policy became <paramref name="policy"/>.</summary>
    public static Notification KindPolicyChanged(EnvironmentKind kind, ApprovalPolicy policy, UserId actor, DateTimeOffset at)
    {
        var notification = new Notification(Guid.CreateVersion7(at), NotificationType.PolicyChanged, at, actor)
        {
            EnvironmentKind = kind,
            Cause = PolicyChangeCause.Policy,
        };
        notification.Keep(policy);
        return notification;
    }

    /// <summary>
    /// The notification that <paramref name="environment"/> changed from
    /// <paramref name="previousKind"/> to <paramref name="kind"/>: its databases without a policy
    /// of their own follow <paramref name="policy"/>, the new kind's. It keeps the identifier of the
    /// event that announced the reclassification, so that the same event never makes two.
    /// </summary>
    public static Notification EnvironmentReclassified(
        Guid eventId,
        string environment,
        EnvironmentKind previousKind,
        EnvironmentKind kind,
        ApprovalPolicy policy,
        UserId actor,
        DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(environment);
        var notification = new Notification(eventId, NotificationType.PolicyChanged, at, actor)
        {
            Cause = PolicyChangeCause.EnvironmentReclassified,
            EnvironmentKind = kind,
            Environment = environment,
            PreviousEnvironmentKind = previousKind,
        };
        notification.Keep(policy);
        return notification;
    }

    /// <summary>
    /// The notification that <paramref name="databaseId"/>, without a policy of its own, moved from
    /// <paramref name="previousEnvironment"/> to <paramref name="environment"/>, of another kind:
    /// it follows <paramref name="policy"/>, the new kind's. It keeps the identifier of the event
    /// that announced the move, so that the same event never makes two.
    /// </summary>
    public static Notification DatabaseMoved(
        Guid eventId,
        DatabaseId databaseId,
        string previousEnvironment,
        EnvironmentKind previousKind,
        string environment,
        EnvironmentKind kind,
        ApprovalPolicy policy,
        UserId actor,
        DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(previousEnvironment);
        ArgumentException.ThrowIfNullOrWhiteSpace(environment);
        var notification = new Notification(eventId, NotificationType.PolicyChanged, at, actor)
        {
            Cause = PolicyChangeCause.DatabaseMoved,
            DatabaseId = databaseId,
            EnvironmentKind = kind,
            Environment = environment,
            PreviousEnvironment = previousEnvironment,
            PreviousEnvironmentKind = previousKind,
        };
        notification.Keep(policy);
        return notification;
    }

    /// <summary>
    /// The notification that a database's own policy became <paramref name="policy"/>, or was
    /// removed when it is <see langword="null"/>.
    /// </summary>
    public static Notification DatabasePolicyChanged(DatabaseId databaseId, ApprovalPolicy? policy, UserId actor, DateTimeOffset at)
    {
        var notification = new Notification(Guid.CreateVersion7(at), NotificationType.PolicyChanged, at, actor)
        {
            DatabaseId = databaseId,
            Cause = PolicyChangeCause.Policy,
        };
        if (policy is not null)
        {
            notification.Keep(policy);
        }

        return notification;
    }

    /// <summary>Records that its deliveries exist.</summary>
    public void MarkExpanded(DateTimeOffset now) => ExpandedAt = now;

    private static NotificationType? TypeOf(AccessRequest request, RequestEvent recorded) => recorded.Kind switch
    {
        RequestEventKind.Submitted => request.Status == RequestStatus.Pending ? NotificationType.RequestSubmitted : null,
        RequestEventKind.Approved => request.Status == RequestStatus.Approved ? NotificationType.RequestApproved : null,
        RequestEventKind.ApprovedByPolicy => NotificationType.RequestApproved,
        RequestEventKind.Refused => NotificationType.RequestRefused,
        RequestEventKind.Cancelled => NotificationType.RequestCancelled,
        RequestEventKind.Lapsed => NotificationType.RequestLapsed,
        RequestEventKind.Expired => NotificationType.GrantExpired,
        RequestEventKind.Relinquished => NotificationType.GrantRelinquished,
        RequestEventKind.Revoked => NotificationType.GrantRevoked,
        _ => throw new ArgumentOutOfRangeException(nameof(recorded), recorded.Kind, "Unknown request event."),
    };

    private void Keep(ApprovalPolicy policy)
    {
        PolicyApprovals = policy.Approvals;
        PolicyMaxDuration = policy.MaxDuration;
        PolicyAutoApprovalUpTo = policy.AutoApproval?.UpTo;
        PolicyAutoApprovalMaxDuration = policy.AutoApproval?.MaxDuration;
    }
}
