using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.DefineEnvironment;

/// <summary>The body of <c>PUT /api/inventory/environments/{name}</c>.</summary>
/// <param name="Kind">Whether the environment is production.</param>
public sealed record DefineEnvironmentRequest(EnvironmentKind Kind);

internal static class DefineEnvironmentEndpoint
{
    public static RouteHandlerBuilder MapDefineEnvironment(this RouteGroupBuilder group)
        => group.MapPut("/environments/{name}", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("DefineEnvironment")
            .WithSummary("Defines an environment, or changes its kind.");

    private static async Task<Results<Created<EnvironmentDetails>, Ok<EnvironmentDetails>>> HandleAsync(
        EnvironmentName name,
        DefineEnvironmentRequest request,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(new DefineEnvironment(name, request.Kind), cancellationToken) switch
        {
            EnvironmentDefined defined => TypedResults.Created(InventoryRoutes.Environment(defined.Environment.Name), defined.Environment),
            EnvironmentClassified classified => TypedResults.Ok(classified.Environment),
            null => throw new InvalidOperationException("Defining an environment returned no outcome."),
        };
}
