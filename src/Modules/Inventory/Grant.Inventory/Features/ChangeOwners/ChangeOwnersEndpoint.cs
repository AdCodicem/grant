using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.ChangeOwners;

/// <summary>The answer to a successful change of the owners.</summary>
/// <param name="Users">The users who own the database, as stored.</param>
/// <param name="Groups">The groups whose members own it, as stored.</param>
/// <param name="Version">The database's version from now on, also its ETag.</param>
public sealed record ChangeOwnersResponse(IReadOnlyList<UserId> Users, IReadOnlyList<GroupName> Groups, ResourceVersion Version);

internal static class ChangeOwnersEndpoint
{
    public static RouteHandlerBuilder MapChangeOwners(this RouteGroupBuilder group)
        => group.MapPut("/databases/{id}/owners", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("ChangeOwners")
            .WithSummary("Replaces the owners of a database, from the version If-Match names.")
            .ProducesVersionProblems();

    private static async Task<Results<Ok<ChangeOwnersResponse>, NotFound, Conflict<ProblemDetails>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        DatabaseId id,
        OwnersPayload request,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (!request.TryToOwners(out var owners, out var invalidOwners))
        {
            return invalidOwners;
        }

        switch (await sender.Send(new ChangeOwners(id, owners, ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken))
        {
            case OwnersChanged changed:
                response.SetETag(changed.Version);
                return TypedResults.Ok(new ChangeOwnersResponse(changed.Owners.Users, changed.Owners.Groups, changed.Version));
            case DatabaseNotFound:
                return TypedResults.NotFound();
            case DatabaseRetired:
                return InventoryProblems.Retired();
            case VersionRequired:
                return ConditionalRequests.VersionRequiredProblem();
            case VersionStale:
                return ConditionalRequests.VersionStaleProblem();
            case null:
                throw new InvalidOperationException("Changing the owners returned no outcome.");
        }
    }
}
