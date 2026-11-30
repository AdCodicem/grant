using Grant.Inventory.Domain;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.ListDatabases;

internal static class ListDatabasesEndpoint
{
    public static RouteHandlerBuilder MapListDatabases(this RouteGroupBuilder group)
        => group.MapGet("/databases", HandleAsync)
            .RequireAuthorization(InventoryModule.ReadPolicy)
            .WithName("ListDatabases")
            .WithSummary("Lists the registered databases, by name.");

    private static async Task<Ok<IReadOnlyList<DatabaseSummary>>> HandleAsync(
        EnvironmentName? environment,
        ISender sender,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await sender.Send(new ListDatabases(environment), cancellationToken));
}
