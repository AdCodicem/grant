using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.RegisterDatabase;

/// <summary>The body of <c>POST /api/inventory/databases</c>.</summary>
/// <param name="Name">The display name.</param>
/// <param name="Engine">The engine that runs the database.</param>
/// <param name="Environment">The environment it belongs to, already defined.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="Owners">Who answers for it (empty lists for none yet).</param>
public sealed record RegisterDatabaseRequest(
    DatabaseName Name,
    DatabaseEngine Engine,
    EnvironmentName Environment,
    DatabaseHosting Hosting,
    HostName Host,
    PortNumber Port,
    CatalogName Catalog,
    OwnersPayload Owners);

/// <summary>The answer to a successful registration.</summary>
/// <param name="Id">The new database's identifier.</param>
public sealed record RegisterDatabaseResponse(DatabaseId Id);

internal static class RegisterDatabaseEndpoint
{
    public static RouteHandlerBuilder MapRegisterDatabase(this RouteGroupBuilder group)
        => group.MapPost("/databases", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("RegisterDatabase")
            .WithSummary("Registers a database in the inventory.");

    private static async Task<Results<Created<RegisterDatabaseResponse>, Conflict<ProblemDetails>, ValidationProblem>> HandleAsync(
        RegisterDatabaseRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (!request.Owners.TryToOwners(out var owners, out var invalidOwners))
        {
            return invalidOwners;
        }

        var outcome = await sender.Send(
            new RegisterDatabase(request.Name, request.Engine, request.Environment, request.Hosting, request.Host, request.Port, request.Catalog, owners),
            cancellationToken);

        return outcome switch
        {
            DatabaseRegistered registered => TypedResults.Created(
                InventoryRoutes.Database(registered.Id),
                new RegisterDatabaseResponse(registered.Id)),
            DatabaseAlreadyRegistered already => TypedResults.Conflict(new ProblemDetails
            {
                Title = "Database already registered",
                Detail = "A database with the same host, port and catalog is already in the inventory.",
                Status = StatusCodes.Status409Conflict,
                Extensions = { ["existing"] = InventoryRoutes.Database(already.ExistingId) },
            }),
            EnvironmentNotDefined notDefined => InventoryProblems.EnvironmentNotDefined(notDefined.Environment),
            null => throw new InvalidOperationException("Registering a database returned no outcome."),
        };
    }
}
