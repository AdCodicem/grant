using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Access.Features.CancelRequest;

/// <summary>Cancels a pending request: its requester only.</summary>
/// <param name="Id">The request.</param>
/// <param name="Caller">Who cancels.</param>
public sealed record CancelRequest(AccessRequestId Id, Caller Caller) : ICommand<RequestChangeOutcome>;

/// <summary>Handles <see cref="CancelRequest"/>.</summary>
public sealed class CancelRequestHandler(AccessDbContext db, ISender sender, TimeProvider clock) : ICommandHandler<CancelRequest, RequestChangeOutcome>
{
    /// <inheritdoc />
    public ValueTask<RequestChangeOutcome> Handle(CancelRequest command, CancellationToken cancellationToken)
        => RequestCommands.ChangeAsync(
            db,
            sender,
            clock,
            command.Id,
            command.Caller,
            (request, _, now) => Check(command.Caller, request, now),
            (request, now) => request.Cancel(now),
            cancellationToken);

    private static RequestChangeOutcome? Check(Caller caller, AccessRequest request, DateTimeOffset now)
    {
        if (caller.Id != request.Requester)
        {
            return new ActionNotAllowed("Only its requester cancels a request.");
        }

        if (request.StatusAt(now) != RequestStatus.Pending)
        {
            return RequestCommands.NotPending;
        }

        return null;
    }
}

internal static class CancelRequestEndpoint
{
    public static RouteHandlerBuilder MapCancelRequest(this RouteGroupBuilder group)
        => group.MapPost("/requests/{id}/cancel", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("CancelRequest")
            .WithSummary("Cancels a pending request: its requester only.");

    private static async Task<Results<Ok<RequestResponse>, NotFound, ProblemHttpResult>> HandleAsync(
        AccessRequestId id,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => RequestCommands.ToResult(await sender.Send(new CancelRequest(id, Caller.From(user)), cancellationToken));
}
