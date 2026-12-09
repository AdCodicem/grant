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

namespace Grant.Access.Features.GetRequest;

/// <summary>Reads a request with its history: its requester, the database's owners and inventory administrators.</summary>
/// <param name="Id">The request.</param>
/// <param name="Caller">Who reads.</param>
public sealed record GetRequest(AccessRequestId Id, Caller Caller) : IQuery<RequestResponse?>;

/// <summary>Handles <see cref="GetRequest"/>.</summary>
public sealed class GetRequestHandler(AccessDbContext db, ISender sender, TimeProvider clock) : IQueryHandler<GetRequest, RequestResponse?>
{
    /// <inheritdoc />
    public async ValueTask<RequestResponse?> Handle(GetRequest query, CancellationToken cancellationToken)
        => await db.FindRequestAsync(query.Id, cancellationToken) is { } request
            && await sender.Send(new GetRequestableDatabase(request.DatabaseId), cancellationToken) is { } database
            && query.Caller.Sees(request, database)
                ? RequestResponse.From(request, database, query.Caller, clock.GetUtcNow(), db.VersionOf(request))
                : null;
}

internal static class GetRequestEndpoint
{
    public static RouteHandlerBuilder MapGetRequest(this RouteGroupBuilder group)
        => group.MapGet("/requests/{id}", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("GetRequest")
            .WithSummary("Reads a request and its history: its requester, the database's owners and inventory administrators.");

    private static async Task<Results<Ok<RequestResponse>, NotFound>> HandleAsync(
        AccessRequestId id,
        ICurrentUser user,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (await sender.Send(new GetRequest(id, Caller.From(user)), cancellationToken) is not { } request)
        {
            return TypedResults.NotFound();
        }

        response.SetETag(request.Version);
        return TypedResults.Ok(request);
    }
}
