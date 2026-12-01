using Grant.Inventory.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.ChangeOwners;

internal static class ChangeOwnersEndpoint
{
    public static RouteHandlerBuilder MapChangeOwners(this RouteGroupBuilder group)
        => group.MapPut("/databases/{id}/owners", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("ChangeOwners")
            .WithSummary("Replaces the owners of a database.");

    private static async Task<Results<Ok<OwnersPayload>, NotFound, Conflict<ProblemDetails>, ValidationProblem>> HandleAsync(
        DatabaseId id,
        OwnersPayload request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (!request.TryToOwners(out var owners, out var invalidOwners))
        {
            return invalidOwners;
        }

        return await sender.Send(new ChangeOwners(id, owners), cancellationToken) switch
        {
            OwnersChanged changed => TypedResults.Ok(OwnersPayload.From(changed.Owners)),
            DatabaseNotFound => TypedResults.NotFound(),
            DatabaseRetired => InventoryProblems.Retired(),
            DatabaseChangedConcurrently => InventoryProblems.ChangedConcurrently(),
            null => throw new InvalidOperationException("Changing the owners returned no outcome."),
        };
    }
}
