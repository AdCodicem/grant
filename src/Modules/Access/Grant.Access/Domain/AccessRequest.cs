using Grant.Access.Contracts;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;

namespace Grant.Access.Domain;

/// <summary>
/// A request for access to a database, and the grant it becomes once approved. Its policy is fixed
/// at submission. Lapse and expiry are derived from the clock on every read; the sweep only records
/// them, so a request past its deadline never reads as pending or active. Each step it records
/// raises its integration event, with the request as it stands after the step.
/// </summary>
public sealed class AccessRequest : IAuditable, IPublishesEvents
{
    /// <summary>How far ahead a request may schedule its start.</summary>
    public static readonly TimeSpan LongestScheduleAhead = TimeSpan.FromDays(30);

    private readonly List<RequestEvent> _history = [];
    private readonly PendingEvents _events = new();

    /// <summary>For EF Core.</summary>
    private AccessRequest()
    {
    }

    private AccessRequest(
        AccessRequestId id,
        DatabaseId databaseId,
        UserId requester,
        AccessProfile profile,
        AccessDuration duration,
        RequestReason reason,
        DateTimeOffset? requestedStart,
        ApprovalPolicy policy,
        PolicySource policySource,
        DateTimeOffset submittedAt,
        DateTimeOffset lapsesAt)
    {
        Id = id;
        DatabaseId = databaseId;
        Requester = requester;
        Profile = profile;
        Duration = duration;
        Reason = reason;
        RequestedStart = requestedStart;
        SubmittedAt = submittedAt;
        LapsesAt = lapsesAt;
        PolicySource = policySource;
        RequiredApprovals = policy.Approvals;
        PolicyMaxDuration = policy.MaxDuration;
        AutoApprovalUpTo = policy.AutoApproval?.UpTo;
        AutoApprovalMaxDuration = policy.AutoApproval?.MaxDuration;
        Status = RequestStatus.Pending;
    }

    /// <summary>The request's identifier.</summary>
    public AccessRequestId Id { get; private set; }

    /// <summary>The database it asks access to.</summary>
    public DatabaseId DatabaseId { get; private set; }

    /// <summary>Who asks.</summary>
    public UserId Requester { get; private set; }

    /// <summary>The profile it asks for, one the database offered at submission.</summary>
    public AccessProfile Profile { get; private set; }

    /// <summary>How long the access lasts, within its policy's longest duration.</summary>
    public AccessDuration Duration { get; private set; }

    /// <summary>Why the requester asks.</summary>
    public RequestReason Reason { get; private set; }

    /// <summary>When the access starts, if the requester scheduled it; otherwise it starts at approval.</summary>
    public DateTimeOffset? RequestedStart { get; private set; }

    /// <summary>When it was submitted.</summary>
    public DateTimeOffset SubmittedAt { get; private set; }

    /// <summary>When it lapses if no one decided it: after the pending lifetime, or at the end of its scheduled window.</summary>
    public DateTimeOffset LapsesAt { get; private set; }

    /// <summary>Whether the policy it was judged by was the database's own or its kind's.</summary>
    public PolicySource PolicySource { get; private set; }

    /// <summary>How many distinct owners approve it, as its policy said at submission.</summary>
    public RequiredApprovals RequiredApprovals { get; private set; }

    /// <summary>Its policy's longest duration, at submission.</summary>
    public AccessDuration PolicyMaxDuration { get; private set; }

    /// <summary>The widest profile its policy approved alone at submission, or <see langword="null"/>.</summary>
    public AccessProfile? AutoApprovalUpTo { get; private set; }

    /// <summary>The longest duration its policy approved alone at submission, or <see langword="null"/>.</summary>
    public AccessDuration? AutoApprovalMaxDuration { get; private set; }

    /// <summary>The policy it was judged by.</summary>
    public ApprovalPolicy Policy => ApprovalPolicy.Create(
        RequiredApprovals,
        PolicyMaxDuration,
        AutoApprovalUpTo is { } upTo && AutoApprovalMaxDuration is { } maxDuration ? new AutoApproval(upTo, maxDuration) : null);

    /// <summary>Its status as recorded; <see cref="StatusAt"/> also derives a lapse.</summary>
    public RequestStatus Status { get; private set; }

    /// <summary>How many owners approved it so far. Changes the row on every approval, so two concurrent approvals conflict.</summary>
    public int ApprovalsReceived { get; private set; }

    /// <summary>When its grant starts, once approved.</summary>
    public DateTimeOffset? GrantStart { get; private set; }

    /// <summary>When its grant ends, once approved.</summary>
    public DateTimeOffset? GrantEnd { get; private set; }

    /// <summary>How its grant ended, once recorded: expired, relinquished or revoked.</summary>
    public GrantState? ClosedAs { get; private set; }

    /// <summary>When its grant ended, once recorded.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>What happened to it, in order once loaded whole.</summary>
    public IReadOnlyList<RequestEvent> History => _history;

    /// <inheritdoc />
    public UserId CreatedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public UserId ModifiedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset ModifiedAt { get; private set; }

    /// <summary>
    /// Submits a request, judged by <paramref name="policy"/>: approved at once when the policy
    /// approves it alone, pending otherwise.
    /// </summary>
    /// <param name="id">The new request's identifier.</param>
    /// <param name="databaseId">The database.</param>
    /// <param name="requester">Who asks.</param>
    /// <param name="profile">The profile asked for, one the database offers.</param>
    /// <param name="duration">How long the access lasts.</param>
    /// <param name="reason">Why the requester asks.</param>
    /// <param name="start">When the access starts, or <see langword="null"/> for at approval.</param>
    /// <param name="policy">The policy in force for the database.</param>
    /// <param name="policySource">Whether that policy is the database's own or its kind's.</param>
    /// <param name="now">The time of submission.</param>
    /// <param name="pendingLifetime">How long an immediate request waits for a decision before it lapses.</param>
    /// <exception cref="ArgumentException">The duration exceeds the policy's longest, or the start is not ahead within 30 days.</exception>
    public static AccessRequest Submit(
        AccessRequestId id,
        DatabaseId databaseId,
        UserId requester,
        AccessProfile profile,
        AccessDuration duration,
        RequestReason reason,
        DateTimeOffset? start,
        ApprovalPolicy policy,
        PolicySource policySource,
        DateTimeOffset now,
        TimeSpan pendingLifetime)
    {
        if (duration > policy.MaxDuration)
        {
            throw new ArgumentException("The duration exceeds the policy's longest.", nameof(duration));
        }

        if (start is { } scheduled && !IsValidStart(scheduled, now))
        {
            throw new ArgumentException("A start is ahead, at most 30 days.", nameof(start));
        }

        // A client may send any offset; instants are kept in UTC, the only offset PostgreSQL stores.
        start = start?.ToUniversalTime();
        var request = new AccessRequest(
            id,
            databaseId,
            requester,
            profile,
            duration,
            reason,
            start,
            policy,
            policySource,
            now,
            start is { } windowStart ? windowStart + duration.Value : now + pendingLifetime);
        request.Record(RequestEventKind.Submitted, requester, now, comment: null);
        if (policy.ApprovesAlone(profile, duration))
        {
            request.Grant(now);
            request.Record(RequestEventKind.ApprovedByPolicy, actor: null, now, comment: null);
        }

        return request;
    }

    /// <summary>Whether <paramref name="start"/> is a start a request may schedule at <paramref name="now"/>.</summary>
    public static bool IsValidStart(DateTimeOffset start, DateTimeOffset now) => start > now && start <= now + LongestScheduleAhead;

    /// <summary>Its status at <paramref name="now"/>: a pending request past its deadline reads lapsed.</summary>
    public RequestStatus StatusAt(DateTimeOffset now)
        => Status == RequestStatus.Pending && now >= LapsesAt ? RequestStatus.Lapsed : Status;

    /// <summary>Its grant's state at <paramref name="now"/>, or <see langword="null"/> when it was not approved.</summary>
    public GrantState? GrantStateAt(DateTimeOffset now)
        => (Status, ClosedAs, GrantStart, GrantEnd) switch
        {
            (not RequestStatus.Approved, _, _, _) => null,
            (_, { } closed, _, _) => closed,
            (_, null, _, { } end) when now >= end => GrantState.Expired,
            (_, null, { } start, _) when now < start => GrantState.Scheduled,
            _ => GrantState.Active,
        };

    /// <summary>Whether it is open at <paramref name="now"/>: pending, or a scheduled or active grant.</summary>
    public bool IsOpenAt(DateTimeOffset now)
        => StatusAt(now) == RequestStatus.Pending || GrantStateAt(now) is GrantState.Scheduled or GrantState.Active;

    /// <summary>Whether <paramref name="user"/> already approved it.</summary>
    public bool HasApproved(UserId user) => _history.Any(step => step.Kind == RequestEventKind.Approved && step.Actor == user);

    /// <summary>Records an owner's approval; the last one it needs makes it a grant.</summary>
    /// <exception cref="InvalidOperationException">It is not pending, the approver is the requester, or they already approved it.</exception>
    public void Approve(UserId approver, DecisionComment? comment, DateTimeOffset now)
    {
        EnsureDecidableBy(approver, now);
        if (HasApproved(approver))
        {
            throw new InvalidOperationException("An owner approves a request once.");
        }

        ApprovalsReceived++;
        if (ApprovalsReceived >= RequiredApprovals.Value)
        {
            Grant(now);
        }

        Record(RequestEventKind.Approved, approver, now, comment);
    }

    /// <summary>Refuses it: one refusal is enough.</summary>
    /// <exception cref="InvalidOperationException">It is not pending, or the approver is the requester.</exception>
    public void Refuse(UserId approver, DecisionComment comment, DateTimeOffset now)
    {
        EnsureDecidableBy(approver, now);
        Status = RequestStatus.Refused;
        Record(RequestEventKind.Refused, approver, now, comment);
    }

    /// <summary>Withdraws it before a decision; its requester only, which the caller checks.</summary>
    /// <exception cref="InvalidOperationException">It is not pending.</exception>
    public void Cancel(DateTimeOffset now)
    {
        EnsurePending(now);
        Status = RequestStatus.Cancelled;
        Record(RequestEventKind.Cancelled, Requester, now, comment: null);
    }

    /// <summary>Gives its grant up before its end; its requester only, which the caller checks.</summary>
    /// <exception cref="InvalidOperationException">Its grant is neither scheduled nor active.</exception>
    public void Relinquish(DateTimeOffset now)
    {
        EnsureOpenGrant(now);
        Close(GrantState.Relinquished, now);
        Record(RequestEventKind.Relinquished, Requester, now, comment: null);
    }

    /// <summary>Ends its grant before its end, with a reason.</summary>
    /// <exception cref="InvalidOperationException">Its grant is neither scheduled nor active.</exception>
    public void Revoke(UserId revoker, DecisionComment reason, DateTimeOffset now)
    {
        EnsureOpenGrant(now);
        Close(GrantState.Revoked, now);
        Record(RequestEventKind.Revoked, revoker, now, reason);
    }

    /// <summary>Records its lapse, at its deadline, if it reached it undecided.</summary>
    /// <returns>Whether it recorded something.</returns>
    public bool RecordLapse(DateTimeOffset now)
    {
        if (Status != RequestStatus.Pending || now < LapsesAt)
        {
            return false;
        }

        Status = RequestStatus.Lapsed;
        Record(RequestEventKind.Lapsed, actor: null, LapsesAt, comment: null);
        return true;
    }

    /// <summary>Records its grant's expiry, at its end, if it reached it.</summary>
    /// <returns>Whether it recorded something.</returns>
    public bool RecordExpiry(DateTimeOffset now)
    {
        if (Status != RequestStatus.Approved || ClosedAs is not null || GrantEnd is not { } end || now < end)
        {
            return false;
        }

        Close(GrantState.Expired, end);
        Record(RequestEventKind.Expired, actor: null, end, comment: null);
        return true;
    }

    private void Grant(DateTimeOffset now)
    {
        // Approved after its scheduled start, it covers what remains of its window.
        var windowStart = RequestedStart ?? now;
        Status = RequestStatus.Approved;
        GrantStart = windowStart > now ? windowStart : now;
        GrantEnd = windowStart + Duration.Value;
    }

    private void Close(GrantState state, DateTimeOffset at)
    {
        ClosedAs = state;
        ClosedAt = at;
    }

    private void EnsurePending(DateTimeOffset now)
    {
        if (StatusAt(now) != RequestStatus.Pending)
        {
            throw new InvalidOperationException("The request is no longer pending.");
        }
    }

    private void EnsureDecidableBy(UserId approver, DateTimeOffset now)
    {
        EnsurePending(now);
        if (approver == Requester)
        {
            throw new InvalidOperationException("No one decides their own request.");
        }
    }

    private void EnsureOpenGrant(DateTimeOffset now)
    {
        if (GrantStateAt(now) is not (GrantState.Scheduled or GrantState.Active))
        {
            throw new InvalidOperationException("The grant is neither scheduled nor active.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<IntegrationEvent> DequeueEvents() => _events.Dequeue();

    // Recorded once its state changed, so that the event describes the request after the step.
    private void Record(RequestEventKind kind, UserId? actor, DateTimeOffset at, DecisionComment? comment)
    {
        var step = new RequestEvent(Id, _history.Count + 1, kind, actor, at, comment);
        _history.Add(step);
        _events.Raise(IntegrationEventOf(step, kind == RequestEventKind.Submitted ? Reason.Value : comment?.Value));
    }

    private AccessRequestEvent IntegrationEventOf(RequestEvent step, string? said)
    {
        var (id, actor, at) = (step.Id, step.Actor ?? UserId.System, step.At);
        AccessRequestEvent raised = step.Kind switch
        {
            RequestEventKind.Submitted => new RequestSubmitted { Id = id, Actor = actor, OccurredAt = at },
            RequestEventKind.Approved or RequestEventKind.ApprovedByPolicy => new RequestApproved
            {
                Id = id,
                Actor = actor,
                OccurredAt = at,
                ByPolicy = step.Kind == RequestEventKind.ApprovedByPolicy,
                Granted = Status == RequestStatus.Approved,
            },
            RequestEventKind.Refused => new RequestRefused { Id = id, Actor = actor, OccurredAt = at },
            RequestEventKind.Cancelled => new RequestCancelled { Id = id, Actor = actor, OccurredAt = at },
            RequestEventKind.Lapsed => new RequestLapsed { Id = id, Actor = actor, OccurredAt = at },
            RequestEventKind.Expired => new GrantExpired { Id = id, Actor = actor, OccurredAt = at },
            RequestEventKind.Relinquished => new GrantRelinquished { Id = id, Actor = actor, OccurredAt = at },
            RequestEventKind.Revoked => new GrantRevoked { Id = id, Actor = actor, OccurredAt = at },
            _ => throw new ArgumentOutOfRangeException(nameof(step), step.Kind, "Unknown request event."),
        };
        return raised with
        {
            RequestId = Id.Value,
            DatabaseId = DatabaseId,
            Requester = Requester,
            Profile = Profile,
            Duration = Duration.Value,
            RequestedStart = RequestedStart,
            GrantStart = GrantStart,
            GrantEnd = GrantEnd,
            ApprovalsRequired = RequiredApprovals.Value,
            ApprovalsReceived = ApprovalsReceived,
            Policy = Policy.ToTerms(),
            PolicySource = PolicySource == PolicySource.Database ? "database" : "environment-kind",
            Comment = said,
        };
    }
}
