using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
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
            .WithSummary("Defines an environment, or changes its kind from the version If-Match names.")
            .ProducesVersionProblems();

    private static async Task<Results<Created<EnvironmentDetails>, Ok<EnvironmentDetails>, ProblemHttpResult>> HandleAsync(
        EnvironmentName name,
        DefineEnvironmentRequest request,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        switch (await sender.Send(new DefineEnvironment(name, request.Kind, ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken))
        {
            case EnvironmentDefined defined:
                response.SetETag(defined.Environment.Version);
                return TypedResults.Created(InventoryRoutes.Environment(defined.Environment.Name), defined.Environment);
            case EnvironmentClassified classified:
                response.SetETag(classified.Environment.Version);
                return TypedResults.Ok(classified.Environment);
            case VersionRequired:
                return ConditionalRequests.VersionRequiredProblem();
            case VersionStale:
                return ConditionalRequests.VersionStaleProblem();
            case null:
                throw new InvalidOperationException("Defining an environment returned no outcome.");
        }
    }
}
