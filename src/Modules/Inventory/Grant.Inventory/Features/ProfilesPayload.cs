using System.Diagnostics.CodeAnalysis;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.Inventory.Features;

/// <summary>The access profiles a database offers, as they cross the wire.</summary>
/// <param name="Profiles">The profiles, at least one.</param>
public sealed record ProfilesPayload(IReadOnlyList<AccessProfile> Profiles)
{
    /// <summary>The profiles, or a validation problem when there is none.</summary>
    internal static bool TryToProfiles(
        IReadOnlyList<AccessProfile> profiles,
        [NotNullWhen(true)] out OfferedProfiles? offered,
        [NotNullWhen(false)] out ValidationProblem? problem)
    {
        if (profiles.Count == 0)
        {
            offered = null;
            problem = TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["profiles"] = ["A database offers at least one profile."] });
            return false;
        }

        offered = OfferedProfiles.Create(profiles);
        problem = null;
        return true;
    }
}
