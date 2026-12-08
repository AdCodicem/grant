using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Features.RegisterDatabase;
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

internal static class EditDatabaseEndpoint
{
    public static RouteHandlerBuilder MapEditDatabase(this RouteGroupBuilder group)
        => group.MapPut("/databases/{id}", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("EditDatabase")
            .WithSummary("Changes a database's attributes, all but its engine.");

    private static async Task<Results<NoContent, NotFound, Conflict<ProblemDetails>, ValidationProblem>> HandleAsync(
        DatabaseId id,
        EditDatabaseRequest request,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(
                new EditDatabase(id, request.Name, request.Environment, request.Hosting, request.Host, request.Port, request.Catalog, request.ConnectionSecret),
                cancellationToken) switch
        {
            DatabaseEdited => TypedResults.NoContent(),
            DatabaseNotFound => TypedResults.NotFound(),
            DatabaseRetired => InventoryProblems.Retired(),
            DatabaseAlreadyRegistered already => InventoryProblems.AlreadyRegistered(already.ExistingId),
            EnvironmentNotDefined notDefined => InventoryProblems.EnvironmentNotDefined(notDefined.Environment),
            DatabaseChangedConcurrently => InventoryProblems.ChangedConcurrently(),
            null => throw new InvalidOperationException("Editing a database returned no outcome."),
        };
}
