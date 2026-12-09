using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.RetireDatabase;

/// <summary>The answer to a successful retirement.</summary>
/// <param name="RetiredAt">When the database was retired.</param>
/// <param name="Version">Its version from now on, also its ETag.</param>
public sealed record RetireDatabaseResponse(DateTimeOffset RetiredAt, ResourceVersion Version);

internal static class RetireDatabaseEndpoint
{
    public static RouteHandlerBuilder MapRetireDatabase(this RouteGroupBuilder group)
        => group.MapPost("/databases/{id}/retire", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("RetireDatabase")
            .WithSummary("Retires a database, from the version If-Match names: it stays listed apart and accepts no change.")
            .ProducesVersionProblems();

    private static async Task<Results<Ok<RetireDatabaseResponse>, NotFound, Conflict<ProblemDetails>, ProblemHttpResult>> HandleAsync(
        DatabaseId id,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        switch (await sender.Send(new RetireDatabase(id, ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken))
        {
            case DatabaseRetiredNow retired:
                response.SetETag(retired.Version);
                return TypedResults.Ok(new RetireDatabaseResponse(retired.RetiredAt, retired.Version));
            case DatabaseNotFound:
                return TypedResults.NotFound();
            case DatabaseRetired:
                return InventoryProblems.Retired();
            case VersionRequired:
                return ConditionalRequests.VersionRequiredProblem();
            case VersionStale:
                return ConditionalRequests.VersionStaleProblem();
            case null:
                throw new InvalidOperationException("Retiring a database returned no outcome.");
        }
    }
}
