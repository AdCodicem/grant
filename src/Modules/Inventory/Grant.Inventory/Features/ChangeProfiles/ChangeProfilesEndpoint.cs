using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Inventory.Features.ChangeProfiles;

/// <summary>The answer to a successful change of the profiles.</summary>
/// <param name="Profiles">The profiles the database offers, as stored.</param>
/// <param name="Version">The database's version from now on, also its ETag.</param>
public sealed record ChangeProfilesResponse(IReadOnlyList<AccessProfile> Profiles, ResourceVersion Version);

internal static class ChangeProfilesEndpoint
{
    public static RouteHandlerBuilder MapChangeProfiles(this RouteGroupBuilder group)
        => group.MapPut("/databases/{id}/profiles", HandleAsync)
            .RequireAuthorization(InventoryModule.WritePolicy)
            .WithName("ChangeProfiles")
            .WithSummary("Replaces the access profiles a database offers, from the version If-Match names.")
            .ProducesVersionProblems();

    private static async Task<Results<Ok<ChangeProfilesResponse>, NotFound, Conflict<ProblemDetails>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        DatabaseId id,
        ProfilesPayload request,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (!ProfilesPayload.TryToProfiles(request.Profiles, out var profiles, out var invalidProfiles))
        {
            return invalidProfiles;
        }

        switch (await sender.Send(new ChangeProfiles(id, profiles, ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken))
        {
            case ProfilesChanged changed:
                response.SetETag(changed.Version);
                return TypedResults.Ok(new ChangeProfilesResponse(changed.Profiles.Profiles, changed.Version));
            case DatabaseNotFound:
                return TypedResults.NotFound();
            case DatabaseRetired:
                return InventoryProblems.Retired();
            case VersionRequired:
                return ConditionalRequests.VersionRequiredProblem();
            case VersionStale:
                return ConditionalRequests.VersionStaleProblem();
            case null:
                throw new InvalidOperationException("Changing the profiles returned no outcome.");
        }
    }
}
