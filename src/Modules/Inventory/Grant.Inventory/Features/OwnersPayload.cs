using System.Diagnostics.CodeAnalysis;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.Inventory.Features;

/// <summary>A database's owners, as they cross the wire.</summary>
/// <param name="Users">The users who own it: their OIDC subject.</param>
/// <param name="Groups">The identity provider's groups whose members own it.</param>
public sealed record OwnersPayload(IReadOnlyList<UserId> Users, IReadOnlyList<GroupName> Groups)
{
    /// <summary>The payload of <paramref name="owners"/>.</summary>
    public static OwnersPayload From(DatabaseOwners owners) => new(owners.Users, owners.Groups);

    /// <summary>The owners, or a validation problem when there are too many.</summary>
    internal bool TryToOwners(out DatabaseOwners owners, [NotNullWhen(false)] out ValidationProblem? problem)
    {
        problem = null;
        if (Users.Count > DatabaseOwners.MaxPerKind || Groups.Count > DatabaseOwners.MaxPerKind)
        {
            owners = DatabaseOwners.None;
            problem = TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["owners"] = [$"A database names at most {DatabaseOwners.MaxPerKind} users and {DatabaseOwners.MaxPerKind} groups as owners."] });
            return false;
        }

        owners = DatabaseOwners.Create(Users, Groups);
        return true;
    }
}
