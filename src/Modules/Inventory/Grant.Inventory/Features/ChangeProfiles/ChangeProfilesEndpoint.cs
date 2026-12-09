using Grant.Inventory.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.ChangeProfiles;

internal static class ChangeProfilesEndpoint
{
    public static RouteHandlerBuilder MapChangeProfiles(this RouteGroupBuilder group)
        => group.MapPut("/databases/{id}/profiles", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("ChangeProfiles")
            .WithSummary("Replaces the access profiles a database offers.");

    private static async Task<Results<Ok<ProfilesPayload>, NotFound, Conflict<ProblemDetails>, ValidationProblem>> HandleAsync(
        DatabaseId id,
        ProfilesPayload request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (!ProfilesPayload.TryToProfiles(request.Profiles, out var profiles, out var invalidProfiles))
        {
            return invalidProfiles;
        }

        return await sender.Send(new ChangeProfiles(id, profiles), cancellationToken) switch
        {
            ProfilesChanged changed => TypedResults.Ok(new ProfilesPayload(changed.Profiles.Profiles)),
            DatabaseNotFound => TypedResults.NotFound(),
            DatabaseRetired => InventoryProblems.Retired(),
            DatabaseChangedConcurrently => InventoryProblems.ChangedConcurrently(),
            null => throw new InvalidOperationException("Changing the profiles returned no outcome."),
        };
    }
}
