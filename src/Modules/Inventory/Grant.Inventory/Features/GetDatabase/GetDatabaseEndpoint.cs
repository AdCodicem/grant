using System.Security.Claims;
using Grant.Inventory.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.GetDatabase;

internal static class GetDatabaseEndpoint
{
    public static RouteHandlerBuilder MapGetDatabase(this RouteGroupBuilder group)
        => group.MapGet("/databases/{id}", HandleAsync)
            .RequireAuthorization(InventoryModule.ReadPolicy)
            .WithName("GetDatabase")
            .WithSummary("Reads one registered database; other users than administrators read only the databases they could request.");

    private static async Task<Results<Ok<DatabaseDetails>, NotFound>> HandleAsync(
        DatabaseId id,
        ClaimsPrincipal user,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(new GetDatabase(id, user.IsInRole(InventoryModule.AdministratorRole)), cancellationToken) is { } details
            ? TypedResults.Ok(details)
            : TypedResults.NotFound();
}
