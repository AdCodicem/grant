using Grant.Inventory.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.RetireDatabase;

internal static class RetireDatabaseEndpoint
{
    public static RouteHandlerBuilder MapRetireDatabase(this RouteGroupBuilder group)
        => group.MapPost("/databases/{id}/retire", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("RetireDatabase")
            .WithSummary("Retires a database: it stays listed apart and accepts no change.");

    private static async Task<Results<NoContent, NotFound, Conflict<ProblemDetails>>> HandleAsync(
        DatabaseId id,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(new RetireDatabase(id), cancellationToken) switch
        {
            DatabaseRetiredNow => TypedResults.NoContent(),
            DatabaseNotFound => TypedResults.NotFound(),
            DatabaseRetired => InventoryProblems.Retired(),
            DatabaseChangedConcurrently => InventoryProblems.ChangedConcurrently(),
            null => throw new InvalidOperationException("Retiring a database returned no outcome."),
        };
}
