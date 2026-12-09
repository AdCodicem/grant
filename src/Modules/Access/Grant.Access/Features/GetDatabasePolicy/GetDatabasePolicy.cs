using Grant.Access.Features.Policies;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Access.Features.GetDatabasePolicy;

/// <summary>Reads the policy that decides a database's requests, if the caller may see the database.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="Caller">Who reads.</param>
public sealed record GetDatabasePolicy(DatabaseId DatabaseId, Caller Caller) : IQuery<DatabasePolicyResponse?>;

/// <summary>Handles <see cref="GetDatabasePolicy"/>.</summary>
public sealed class GetDatabasePolicyHandler(AccessDbContext db, ISender sender) : IQueryHandler<GetDatabasePolicy, DatabasePolicyResponse?>
{
    /// <inheritdoc />
    public async ValueTask<DatabasePolicyResponse?> Handle(GetDatabasePolicy query, CancellationToken cancellationToken)
        => await sender.Send(new GetRequestableDatabase(query.DatabaseId), cancellationToken) is { } database && query.Caller.Sees(database)
            ? await db.DescribeAsync(database, cancellationToken)
            : null;
}

internal static class GetDatabasePolicyEndpoint
{
    public static RouteHandlerBuilder MapGetDatabasePolicy(this RouteGroupBuilder group)
        => group.MapGet("/databases/{id}/policy", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("GetDatabasePolicy")
            .WithSummary("Reads the approval policy that decides a database's requests.");

    private static async Task<Results<Ok<DatabasePolicyResponse>, NotFound>> HandleAsync(
        DatabaseId id,
        ICurrentUser user,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (await sender.Send(new GetDatabasePolicy(id, Caller.From(user)), cancellationToken) is not { } policy)
        {
            return TypedResults.NotFound();
        }

        if (policy.Version is { } version)
        {
            response.SetETag(version);
        }

        return TypedResults.Ok(policy);
    }
}
