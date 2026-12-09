using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Grant.Access.Features.ListMyRequests;

/// <summary>Lists the caller's own requests and grants, newest first.</summary>
/// <param name="Caller">Who reads.</param>
public sealed record ListMyRequests(Caller Caller) : IQuery<IReadOnlyList<RequestResponse>>;

/// <summary>Handles <see cref="ListMyRequests"/>.</summary>
public sealed class ListMyRequestsHandler(AccessDbContext db, ISender sender, TimeProvider clock) : IQueryHandler<ListMyRequests, IReadOnlyList<RequestResponse>>
{
    /// <summary>The most requests listed; the oldest beyond it are left out.</summary>
    public const int Limit = 200;

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestResponse>> Handle(ListMyRequests query, CancellationToken cancellationToken)
    {
        var requests = await db.WithHistory()
            .AsSplitQuery()
            .Where(request => request.Requester == query.Caller.Id)
            .OrderByDescending(request => request.SubmittedAt)
            .ThenByDescending(request => request.Id)
            .Take(Limit)
            .ToListAsync(cancellationToken);
        return await sender.DescribeAsync(db, requests, query.Caller, clock.GetUtcNow(), cancellationToken);
    }
}

internal static class ListMyRequestsEndpoint
{
    public static RouteHandlerBuilder MapListMyRequests(this RouteGroupBuilder group)
        => group.MapGet("/requests", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("ListMyRequests")
            .WithSummary("Lists the caller's own requests and grants, newest first.");

    private static async Task<Ok<IReadOnlyList<RequestResponse>>> HandleAsync(ICurrentUser user, ISender sender, CancellationToken cancellationToken)
        => TypedResults.Ok(await sender.Send(new ListMyRequests(Caller.From(user)), cancellationToken));
}
