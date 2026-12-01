using Grant.Inventory.Features.DefineEnvironment;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.ListEnvironments;

internal static class ListEnvironmentsEndpoint
{
    public static RouteHandlerBuilder MapListEnvironments(this RouteGroupBuilder group)
        => group.MapGet("/environments", HandleAsync)
            .RequireAuthorization(InventoryModule.ReadPolicy)
            .WithName("ListEnvironments")
            .WithSummary("Lists the environments and their kind, by slug.");

    private static async Task<Ok<IReadOnlyList<EnvironmentDetails>>> HandleAsync(ISender sender, CancellationToken cancellationToken)
        => TypedResults.Ok(await sender.Send(new ListEnvironments(), cancellationToken));
}
