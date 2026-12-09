using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Access.Features.RefuseRequest;

/// <summary>The body of a refusal.</summary>
/// <param name="Comment">Why the request is refused: required.</param>
public sealed record RefusalPayload(DecisionComment Comment);

/// <summary>Refuses a request: an owner of its database, not its requester. One refusal refuses.</summary>
/// <param name="Id">The request.</param>
/// <param name="Caller">Who refuses.</param>
/// <param name="Comment">Why.</param>
public sealed record RefuseRequest(AccessRequestId Id, Caller Caller, DecisionComment Comment) : ICommand<RequestChangeOutcome>;

/// <summary>Handles <see cref="RefuseRequest"/>.</summary>
public sealed class RefuseRequestHandler(AccessDbContext db, ISender sender, TimeProvider clock) : ICommandHandler<RefuseRequest, RequestChangeOutcome>
{
    /// <inheritdoc />
    public ValueTask<RequestChangeOutcome> Handle(RefuseRequest command, CancellationToken cancellationToken)
        => RequestCommands.ChangeAsync(
            db,
            sender,
            clock,
            command.Id,
            command.Caller,
            (request, database, now) => DecisionRules.Check(command.Caller, request, database, now),
            (request, now) => request.Refuse(command.Caller.Id, command.Comment, now),
            cancellationToken);
}

internal static class RefuseRequestEndpoint
{
    public static RouteHandlerBuilder MapRefuseRequest(this RouteGroupBuilder group)
        => group.MapPost("/requests/{id}/refuse", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("RefuseRequest")
            .WithSummary("Refuses a request, with a comment: an owner of its database, never its requester.");

    private static async Task<Results<Ok<RequestResponse>, NotFound, ProblemHttpResult>> HandleAsync(
        AccessRequestId id,
        RefusalPayload request,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => RequestCommands.ToResult(await sender.Send(new RefuseRequest(id, Caller.From(user), request.Comment), cancellationToken));
}
