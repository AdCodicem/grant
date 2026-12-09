using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Access.Features.RelinquishGrant;

/// <summary>Gives a scheduled or active grant up: its requester only.</summary>
/// <param name="Id">The request the grant came from.</param>
/// <param name="Caller">Who relinquishes.</param>
public sealed record RelinquishGrant(AccessRequestId Id, Caller Caller) : ICommand<RequestChangeOutcome>;

/// <summary>Handles <see cref="RelinquishGrant"/>.</summary>
public sealed class RelinquishGrantHandler(AccessDbContext db, ISender sender, TimeProvider clock) : ICommandHandler<RelinquishGrant, RequestChangeOutcome>
{
    /// <inheritdoc />
    public ValueTask<RequestChangeOutcome> Handle(RelinquishGrant command, CancellationToken cancellationToken)
        => RequestCommands.ChangeAsync(
            db,
            sender,
            clock,
            command.Id,
            command.Caller,
            (request, _, now) => Check(command.Caller, request, now),
            (request, now) => request.Relinquish(now),
            cancellationToken);

    private static RequestChangeOutcome? Check(Caller caller, AccessRequest request, DateTimeOffset now)
    {
        if (caller.Id != request.Requester)
        {
            return new ActionNotAllowed("Only its requester relinquishes a grant.");
        }

        if (!RequestRules.HasOpenGrant(request, now))
        {
            return RequestCommands.NoOpenGrant;
        }

        return null;
    }
}

internal static class RelinquishGrantEndpoint
{
    public static RouteHandlerBuilder MapRelinquishGrant(this RouteGroupBuilder group)
        => group.MapPost("/requests/{id}/relinquish", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("RelinquishGrant")
            .WithSummary("Gives a scheduled or active grant up: its requester only.");

    private static async Task<Results<Ok<RequestResponse>, NotFound, ProblemHttpResult>> HandleAsync(
        AccessRequestId id,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => RequestCommands.ToResult(await sender.Send(new RelinquishGrant(id, Caller.From(user)), cancellationToken));
}
