using Grant.Access.Domain;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;

namespace Grant.Access.Features.Requests;

/// <summary>Who may see a request, and do what to it.</summary>
internal static class RequestRules
{
    /// <summary>Its requester, the database's owners and inventory administrators see a request.</summary>
    public static bool Sees(this Caller caller, AccessRequest request, RequestableDatabase database)
        => caller.Id == request.Requester || caller.IsAdministrator || caller.Owns(database);

    /// <summary>
    /// An owner decides a pending request, never their own, once, and not on a retired database.
    /// Inventory administrators decide only the databases they own.
    /// </summary>
    public static bool MayDecide(this Caller caller, AccessRequest request, RequestableDatabase database, DateTimeOffset now)
        => request.StatusAt(now) == RequestStatus.Pending
            && !database.IsRetired
            && caller.Owns(database)
            && caller.Id != request.Requester
            && !request.HasApproved(caller.Id);

    /// <summary>Its requester cancels a pending request.</summary>
    public static bool MayCancel(this Caller caller, AccessRequest request, DateTimeOffset now)
        => caller.Id == request.Requester && request.StatusAt(now) == RequestStatus.Pending;

    /// <summary>Its requester relinquishes a scheduled or active grant.</summary>
    public static bool MayRelinquish(this Caller caller, AccessRequest request, DateTimeOffset now)
        => caller.Id == request.Requester && HasOpenGrant(request, now);

    /// <summary>An owner of the database or an inventory administrator revokes a scheduled or active grant.</summary>
    public static bool MayRevoke(this Caller caller, AccessRequest request, RequestableDatabase database, DateTimeOffset now)
        => (caller.IsAdministrator || caller.Owns(database)) && HasOpenGrant(request, now);

    public static bool HasOpenGrant(AccessRequest request, DateTimeOffset now)
        => request.GrantStateAt(now) is GrantState.Scheduled or GrantState.Active;

    public static IReadOnlyList<RequestAction> ActionsOf(Caller caller, AccessRequest request, RequestableDatabase database, DateTimeOffset now)
    {
        List<RequestAction> actions = [];
        if (caller.MayDecide(request, database, now))
        {
            actions.Add(RequestAction.Approve);
            actions.Add(RequestAction.Refuse);
        }

        if (caller.MayCancel(request, now))
        {
            actions.Add(RequestAction.Cancel);
        }

        if (caller.MayRelinquish(request, now))
        {
            actions.Add(RequestAction.Relinquish);
        }

        if (caller.MayRevoke(request, database, now))
        {
            actions.Add(RequestAction.Revoke);
        }

        return actions;
    }

    /// <summary>
    /// Whether anyone but the requester could approve a request: a group, or enough users other
    /// than the requester for the approvals it needs.
    /// </summary>
    public static bool CanBeApproved(RequestableDatabase database, UserId requester, RequiredApprovals approvals)
        => database.OwnerGroups.Count > 0 || database.OwnerUsers.Count(owner => owner != requester) >= approvals.Value;
}
