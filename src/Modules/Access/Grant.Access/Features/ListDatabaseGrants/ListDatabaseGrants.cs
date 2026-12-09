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

namespace Grant.Access.Features.ListDatabaseGrants;

/// <summary>Lists a database's scheduled and active grants: its owners and inventory administrators.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="Caller">Who reads.</param>
public sealed record ListDatabaseGrants(DatabaseId DatabaseId, Caller Caller) : IQuery<ListDatabaseGrantsOutcome>;

/// <summary>The database's open grants, by start.</summary>
/// <param name="Grants">The grants.</param>
public sealed record DatabaseGrants(IReadOnlyList<RequestResponse> Grants);

/// <summary>What listing a database's grants found.</summary>
public union ListDatabaseGrantsOutcome(DatabaseGrants, DatabaseNotFound, NotAnOwner);

/// <summary>Handles <see cref="ListDatabaseGrants"/>.</summary>
public sealed class ListDatabaseGrantsHandler(AccessDbContext db, ISender sender, TimeProvider clock) : IQueryHandler<ListDatabaseGrants, ListDatabaseGrantsOutcome>
{
    /// <inheritdoc />
    public async ValueTask<ListDatabaseGrantsOutcome> Handle(ListDatabaseGrants query, CancellationToken cancellationToken)
    {
        var caller = query.Caller;
        if (await sender.Send(new GetRequestableDatabase(query.DatabaseId), cancellationToken) is not { } database || !caller.Sees(database))
        {
            return new DatabaseNotFound();
        }

        if (!caller.IsAdministrator && !caller.Owns(database))
        {
            return new NotAnOwner();
        }

        var now = clock.GetUtcNow();
        var grants = await db.WithHistory()
            .AsSplitQuery()
            .Where(request => request.DatabaseId == database.Id
                && request.Status == RequestStatus.Approved
                && request.ClosedAs == null
                && request.GrantEnd > now)
            .OrderBy(request => request.GrantStart)
            .ThenBy(request => request.Id)
            .ToListAsync(cancellationToken);
        return new DatabaseGrants([.. grants.Select(request => RequestResponse.From(request, database, caller, now, db.VersionOf(request)))]);
    }
}

internal static class ListDatabaseGrantsEndpoint
{
    public static RouteHandlerBuilder MapListDatabaseGrants(this RouteGroupBuilder group)
        => group.MapGet("/databases/{id}/grants", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("ListDatabaseGrants")
            .WithSummary("Lists a database's scheduled and active grants: its owners and inventory administrators.");

    private static async Task<Results<Ok<IReadOnlyList<RequestResponse>>, NotFound, ProblemHttpResult>> HandleAsync(
        DatabaseId id,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(new ListDatabaseGrants(id, Caller.From(user)), cancellationToken) switch
        {
            DatabaseGrants grants => TypedResults.Ok(grants.Grants),
            DatabaseNotFound => TypedResults.NotFound(),
            NotAnOwner => AccessProblems.NotAnOwner(),
            null => throw new InvalidOperationException("Listing a database's grants returned no outcome."),
        };
}
