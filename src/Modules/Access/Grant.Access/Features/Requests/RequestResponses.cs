using System.Text.Json.Serialization;
using Grant.Access.Domain;
using Grant.Access.Features.Policies;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;

namespace Grant.Access.Features.Requests;

/// <summary>What the caller may do to a request now.</summary>
public enum RequestAction
{
    /// <summary>Approve it: an owner who is not its requester and has not approved it yet.</summary>
    [JsonStringEnumMemberName("approve")]
    Approve = 1,

    /// <summary>Refuse it, with a comment.</summary>
    [JsonStringEnumMemberName("refuse")]
    Refuse = 2,

    /// <summary>Cancel it: its requester, while it is pending.</summary>
    [JsonStringEnumMemberName("cancel")]
    Cancel = 3,

    /// <summary>Give its grant up: its requester, while the grant is scheduled or active.</summary>
    [JsonStringEnumMemberName("relinquish")]
    Relinquish = 4,

    /// <summary>Revoke its grant, with a reason: an owner or an inventory administrator.</summary>
    [JsonStringEnumMemberName("revoke")]
    Revoke = 5,
}

/// <summary>The database a request names.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Name">Its name in the inventory.</param>
/// <param name="EnvironmentKind">The kind of its environment.</param>
public sealed record RequestDatabase(DatabaseId Id, string Name, EnvironmentKind EnvironmentKind);

/// <summary>The policy a request was judged by, fixed at submission.</summary>
/// <param name="Source">Whether it was the database's own or its kind's.</param>
/// <param name="Approvals">How many distinct owners approve the request.</param>
/// <param name="MaxDuration">The longest duration it allowed.</param>
/// <param name="AutoApproval">When it approved a request alone, or <see langword="null"/> for never.</param>
public sealed record RequestPolicy(PolicySource Source, RequiredApprovals Approvals, AccessDuration MaxDuration, AutoApprovalPayload? AutoApproval);

/// <summary>The grant of an approved request.</summary>
/// <param name="State">Where it stands now.</param>
/// <param name="Start">When it starts, or started.</param>
/// <param name="End">When it ends, unless relinquished or revoked earlier.</param>
/// <param name="ClosedAt">When it ended, once recorded.</param>
public sealed record GrantResponse(GrantState State, DateTimeOffset Start, DateTimeOffset End, DateTimeOffset? ClosedAt);

/// <summary>One step of a request's history.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Actor">Who did it, or <see langword="null"/> when Grant did.</param>
/// <param name="At">When.</param>
/// <param name="Comment">What its actor said, if anything.</param>
public sealed record RequestEventResponse(RequestEventKind Kind, UserId? Actor, DateTimeOffset At, DecisionComment? Comment);

/// <summary>An access request, and its grant once approved, as the caller sees it now.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Database">The database it names.</param>
/// <param name="Requester">Who asked.</param>
/// <param name="Profile">The profile asked for.</param>
/// <param name="Duration">How long the access lasts.</param>
/// <param name="Reason">Why the requester asked.</param>
/// <param name="Start">When the access starts, if scheduled; otherwise at approval.</param>
/// <param name="SubmittedAt">When it was submitted.</param>
/// <param name="LapsesAt">When it lapses if no one decides it.</param>
/// <param name="Status">Where it stands now.</param>
/// <param name="Policy">The policy it was judged by.</param>
/// <param name="ApprovalsReceived">How many owners approved it.</param>
/// <param name="Grant">Its grant, once approved.</param>
/// <param name="Actions">What the caller may do to it now.</param>
/// <param name="History">What happened to it, in order.</param>
/// <param name="Version">Its version.</param>
public sealed record RequestResponse(
    AccessRequestId Id,
    RequestDatabase Database,
    UserId Requester,
    AccessProfile Profile,
    AccessDuration Duration,
    RequestReason Reason,
    DateTimeOffset? Start,
    DateTimeOffset SubmittedAt,
    DateTimeOffset LapsesAt,
    RequestStatus Status,
    RequestPolicy Policy,
    int ApprovalsReceived,
    GrantResponse? Grant,
    IReadOnlyList<RequestAction> Actions,
    IReadOnlyList<RequestEventResponse> History,
    ResourceVersion Version)
{
    internal static RequestResponse From(AccessRequest request, RequestableDatabase database, Caller caller, DateTimeOffset now, ResourceVersion version)
    {
        var policy = request.Policy;
        return new(
            request.Id,
            new RequestDatabase(database.Id, database.Name, database.EnvironmentKind),
            request.Requester,
            request.Profile,
            request.Duration,
            request.Reason,
            request.RequestedStart,
            request.SubmittedAt,
            request.LapsesAt,
            request.StatusAt(now),
            new RequestPolicy(request.PolicySource, policy.Approvals, policy.MaxDuration, AutoApprovalPayload.From(policy.AutoApproval)),
            request.ApprovalsReceived,
            request.GrantStateAt(now) is { } state && request.GrantStart is { } start && request.GrantEnd is { } end
                ? new GrantResponse(state, start, end, request.ClosedAt)
                : null,
            RequestRules.ActionsOf(caller, request, database, now),
            [.. request.History.OrderBy(step => step.Sequence)
                .Select(step => new RequestEventResponse(step.Kind, step.Actor, step.At, step.Comment))],
            version);
    }
}
