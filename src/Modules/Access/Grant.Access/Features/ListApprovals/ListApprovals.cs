using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Grant.Access.Features.ListApprovals;

/// <summary>Lists the pending requests the caller may decide now, oldest first.</summary>
/// <param name="Caller">Who reads.</param>
public sealed record ListApprovals(Caller Caller) : IQuery<IReadOnlyList<RequestResponse>>;

/// <summary>Handles <see cref="ListApprovals"/>.</summary>
public sealed class ListApprovalsHandler(AccessDbContext db, ISender sender, TimeProvider clock) : IQueryHandler<ListApprovals, IReadOnlyList<RequestResponse>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestResponse>> Handle(ListApprovals query, CancellationToken cancellationToken)
    {
        var caller = query.Caller;
        var owned = (await sender.Send(new ListOwnedDatabases(caller.Id, caller.Groups), cancellationToken))
            .Where(database => !database.IsRetired)
            .ToDictionary(database => database.Id);
        if (owned.Count == 0)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var ids = owned.Keys.ToList();
        var pending = await db.WithHistory()
            .AsSplitQuery()
            .Where(request => ids.Contains(request.DatabaseId)
                && request.Status == RequestStatus.Pending
                && request.LapsesAt > now
                && request.Requester != caller.Id)
            .OrderBy(request => request.SubmittedAt)
            .ThenBy(request => request.Id)
            .ToListAsync(cancellationToken);
        return [.. pending
            .Where(request => caller.MayDecide(request, owned[request.DatabaseId], now))
            .Select(request => RequestResponse.From(request, owned[request.DatabaseId], caller, now, db.VersionOf(request)))];
    }
}

internal static class ListApprovalsEndpoint
{
    public static RouteHandlerBuilder MapListApprovals(this RouteGroupBuilder group)
        => group.MapGet("/approvals", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("ListApprovals")
            .WithSummary("Lists the pending requests the caller may decide now, oldest first.");

    private static async Task<Ok<IReadOnlyList<RequestResponse>>> HandleAsync(ICurrentUser user, ISender sender, CancellationToken cancellationToken)
        => TypedResults.Ok(await sender.Send(new ListApprovals(Caller.From(user)), cancellationToken));
}
