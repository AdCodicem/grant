using System.Security.Claims;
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
            .WithSummary(
                "Lists the registered databases, by name. ?status= is active (the default) or retired, administrators only; "
                + "?environment= filters by slug, ?kind= by production or non-production. Other users than administrators "
                + "see only the databases they could request.");

    private static async Task<Results<Ok<IReadOnlyList<DatabaseSummary>>, ValidationProblem, ForbidHttpResult>> HandleAsync(
        string? status,
        EnvironmentName? environment,
        string? kind,
        ClaimsPrincipal user,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var statusFilter = DatabaseStatus.Active;
        if (status is not null && !WireNames.TryParse(status, out statusFilter))
        {
            return Invalid("status", "The status is 'active' or 'retired'.");
        }

        EnvironmentKind? kindFilter = null;
        if (kind is not null)
        {
            if (!WireNames.TryParse<EnvironmentKind>(kind, out var parsed))
            {
                return Invalid("kind", "The kind is 'production' or 'non-production'.");
            }

            kindFilter = parsed;
        }

        var administrator = user.IsInRole(InventoryModule.AdministratorRole);
        if (statusFilter == DatabaseStatus.Retired && !administrator)
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await sender.Send(new ListDatabases(statusFilter, environment, kindFilter, administrator), cancellationToken));
    }

    private static ValidationProblem Invalid(string parameter, string message)
        => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [parameter] = [message] });
}
