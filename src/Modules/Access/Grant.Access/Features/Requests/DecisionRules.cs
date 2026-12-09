using Grant.Access.Domain;
using Grant.Inventory.Contracts;

namespace Grant.Access.Features.Requests;

/// <summary>Why a caller may not decide a request now, if they may not.</summary>
internal static class DecisionRules
{
    public static RequestChangeOutcome? Check(Caller caller, AccessRequest request, RequestableDatabase database, DateTimeOffset now)
    {
        if (caller.Id == request.Requester)
        {
            return new ActionNotAllowed("No one decides their own request.");
        }

        if (!caller.Owns(database))
        {
            return new ActionNotAllowed("Only an owner of the database decides its requests.");
        }

        if (request.StatusAt(now) != RequestStatus.Pending)
        {
            return RequestCommands.NotPending;
        }

        if (database.IsRetired)
        {
            return RequestCommands.Retired;
        }

        if (request.HasApproved(caller.Id))
        {
            return new RequestStateConflict("Already approved", "You approved this request already: it waits for another owner.");
        }

        return null;
    }
}
