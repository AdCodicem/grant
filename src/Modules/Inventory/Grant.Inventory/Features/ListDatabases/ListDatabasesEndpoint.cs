using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Serialization;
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
            .WithSummary("Lists the registered databases, by name; filters by environment slug and by kind (production, non-production).");

    private static async Task<Results<Ok<IReadOnlyList<DatabaseSummary>>, ValidationProblem>> HandleAsync(
        EnvironmentName? environment,
        string? kind,
        ISender sender,
        CancellationToken cancellationToken)
    {
        EnvironmentKind? kindFilter = null;
        if (kind is not null)
        {
            if (!WireNames.TryParse<EnvironmentKind>(kind, out var parsed))
            {
                return TypedResults.ValidationProblem(
                    new Dictionary<string, string[]> { ["kind"] = ["The kind is 'production' or 'non-production'."] });
            }

            kindFilter = parsed;
        }

        return TypedResults.Ok(await sender.Send(new ListDatabases(environment, kindFilter), cancellationToken));
    }
}
