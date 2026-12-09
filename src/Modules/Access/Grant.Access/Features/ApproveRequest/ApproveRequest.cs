using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Access.Features.ApproveRequest;

/// <summary>The body of an approval: an optional comment.</summary>
/// <param name="Comment">What the approver says, if anything.</param>
public sealed record ApprovalPayload(DecisionComment? Comment = null);

/// <summary>Approves a request: an owner of its database, not its requester, once.</summary>
/// <param name="Id">The request.</param>
/// <param name="Caller">Who approves.</param>
/// <param name="Comment">What they say, if anything.</param>
public sealed record ApproveRequest(AccessRequestId Id, Caller Caller, DecisionComment? Comment) : ICommand<RequestChangeOutcome>;

/// <summary>Handles <see cref="ApproveRequest"/>.</summary>
public sealed class ApproveRequestHandler(AccessDbContext db, ISender sender, TimeProvider clock) : ICommandHandler<ApproveRequest, RequestChangeOutcome>
{
    /// <inheritdoc />
    public ValueTask<RequestChangeOutcome> Handle(ApproveRequest command, CancellationToken cancellationToken)
        => RequestCommands.ChangeAsync(
            db,
            sender,
            clock,
            command.Id,
            command.Caller,
            (request, database, now) => DecisionRules.Check(command.Caller, request, database, now),
            (request, now) => request.Approve(command.Caller.Id, command.Comment, now),
            cancellationToken);
}

internal static class ApproveRequestEndpoint
{
    public static RouteHandlerBuilder MapApproveRequest(this RouteGroupBuilder group)
        => group.MapPost("/requests/{id}/approve", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("ApproveRequest")
            .WithSummary("Approves a request: an owner of its database, never its requester, once; the last approval it needs makes it a grant.");

    private static async Task<Results<Ok<RequestResponse>, NotFound, ProblemHttpResult>> HandleAsync(
        AccessRequestId id,
        ApprovalPayload? request,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => RequestCommands.ToResult(await sender.Send(new ApproveRequest(id, Caller.From(user), request?.Comment), cancellationToken));
}
