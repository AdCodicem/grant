using Grant.Inventory.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.CheckConnection;

internal static class CheckConnectionEndpoint
{
    public static RouteHandlerBuilder MapCheckConnection(this RouteGroupBuilder group)
        => group.MapPost("/databases/{id}/connection-check", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("CheckConnection")
            .WithSummary("Checks whether Grant reaches the database's server, signs in with its secret and finds a supported engine.");

    private static async Task<Results<Ok<ConnectionCheckResult>, NotFound, Conflict<ProblemDetails>>> HandleAsync(
        DatabaseId id,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(new CheckConnection(id), cancellationToken) switch
        {
            ConnectionCheckResult result => TypedResults.Ok(result),
            DatabaseNotFound => TypedResults.NotFound(),
            DatabaseRetired => InventoryProblems.Retired(),
            null => throw new InvalidOperationException("Checking the connection returned no outcome."),
        };
}
