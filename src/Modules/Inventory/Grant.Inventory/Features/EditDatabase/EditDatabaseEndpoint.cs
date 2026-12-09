using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Features.RegisterDatabase;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.EditDatabase;

/// <summary>The body of <c>PUT /api/inventory/databases/{id}</c>: every attribute but the engine.</summary>
/// <param name="Name">The display name.</param>
/// <param name="Environment">The environment it belongs to, already defined.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="ConnectionSecret">The secret that holds Grant's credential for the server, or <see langword="null"/>.</param>
public sealed record EditDatabaseRequest(
    DatabaseName Name,
    EnvironmentName Environment,
    DatabaseHosting Hosting,
    HostName Host,
    PortNumber Port,
    CatalogName Catalog,
    SecretName? ConnectionSecret);

/// <summary>The answer to a successful edit.</summary>
/// <param name="Version">The database's version from now on, also its ETag.</param>
public sealed record EditDatabaseResponse(ResourceVersion Version);

internal static class EditDatabaseEndpoint
{
    public static RouteHandlerBuilder MapEditDatabase(this RouteGroupBuilder group)
        => group.MapPut("/databases/{id}", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("EditDatabase")
            .WithSummary("Changes a database's attributes, all but its engine, from the version If-Match names.")
            .ProducesVersionProblems();

    private static async Task<Results<Ok<EditDatabaseResponse>, NotFound, Conflict<ProblemDetails>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        DatabaseId id,
        EditDatabaseRequest request,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var command = new EditDatabase(
            id, request.Name, request.Environment, request.Hosting, request.Host, request.Port, request.Catalog, request.ConnectionSecret,
            ConditionalRequests.ParseIfMatch(ifMatch));
        switch (await sender.Send(command, cancellationToken))
        {
            case DatabaseEdited edited:
                response.SetETag(edited.Version);
                return TypedResults.Ok(new EditDatabaseResponse(edited.Version));
            case DatabaseNotFound:
                return TypedResults.NotFound();
            case DatabaseRetired:
                return InventoryProblems.Retired();
            case VersionRequired:
                return ConditionalRequests.VersionRequiredProblem();
            case VersionStale:
                return ConditionalRequests.VersionStaleProblem();
            case DatabaseAlreadyRegistered already:
                return InventoryProblems.AlreadyRegistered(already.ExistingId);
            case EnvironmentNotDefined notDefined:
                return InventoryProblems.EnvironmentNotDefined(notDefined.Environment);
            case null:
                throw new InvalidOperationException("Editing a database returned no outcome.");
        }
    }
}
