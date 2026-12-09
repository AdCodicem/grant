using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Access.Features.RevokeGrant;

/// <summary>The body of a revocation.</summary>
/// <param name="Reason">Why the grant is revoked: required.</param>
public sealed record RevocationPayload(DecisionComment Reason);

/// <summary>Ends a scheduled or active grant, with a reason: an owner of its database or an inventory administrator.</summary>
/// <param name="Id">The request the grant came from.</param>
/// <param name="Caller">Who revokes.</param>
/// <param name="Reason">Why.</param>
public sealed record RevokeGrant(AccessRequestId Id, Caller Caller, DecisionComment Reason) : ICommand<RequestChangeOutcome>;

/// <summary>Handles <see cref="RevokeGrant"/>.</summary>
public sealed class RevokeGrantHandler(AccessDbContext db, ISender sender, TimeProvider clock) : ICommandHandler<RevokeGrant, RequestChangeOutcome>
{
    /// <inheritdoc />
    public ValueTask<RequestChangeOutcome> Handle(RevokeGrant command, CancellationToken cancellationToken)
        => RequestCommands.ChangeAsync(
            db,
            sender,
            clock,
            command.Id,
            command.Caller,
            (request, database, now) => Check(command.Caller, request, database, now),
            (request, now) => request.Revoke(command.Caller.Id, command.Reason, now),
            cancellationToken);

    private static RequestChangeOutcome? Check(Caller caller, AccessRequest request, RequestableDatabase database, DateTimeOffset now)
    {
        if (!caller.IsAdministrator && !caller.Owns(database))
        {
            return new ActionNotAllowed("Only an owner of the database or an inventory administrator revokes a grant.");
        }

        if (!RequestRules.HasOpenGrant(request, now))
        {
            return RequestCommands.NoOpenGrant;
        }

        return null;
    }
}

internal static class RevokeGrantEndpoint
{
    public static RouteHandlerBuilder MapRevokeGrant(this RouteGroupBuilder group)
        => group.MapPost("/requests/{id}/revoke", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("RevokeGrant")
            .WithSummary("Revokes a scheduled or active grant, with a reason: an owner of its database or an inventory administrator.");

    private static async Task<Results<Ok<RequestResponse>, NotFound, ProblemHttpResult>> HandleAsync(
        AccessRequestId id,
        RevocationPayload request,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => RequestCommands.ToResult(await sender.Send(new RevokeGrant(id, Caller.From(user), request.Reason), cancellationToken));
}
