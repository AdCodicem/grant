using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.Access.Features;

/// <summary>Who calls: their subject, their groups and whether they administer the inventory.</summary>
/// <param name="Id">The caller's subject.</param>
/// <param name="Groups">The caller's groups, as their session gives them.</param>
/// <param name="IsAdministrator">Whether the caller holds the inventory administrator role.</param>
public sealed record Caller(UserId Id, IReadOnlyList<GroupName> Groups, bool IsAdministrator)
{
    /// <summary>The signed-in user of the request.</summary>
    public static Caller From(ICurrentUser user) => new(user.Id, user.Groups, user.IsInRole(InventoryRoles.Administrator));

    /// <summary>Whether the caller owns <paramref name="database"/>.</summary>
    public bool Owns(RequestableDatabase database) => database.IsOwnedBy(Id, Groups);

    /// <summary>
    /// Whether the caller may change the policy in force for <paramref name="database"/>: its
    /// owners give it its own, administrators that and every kind's.
    /// </summary>
    public bool MayChangePolicyOf(RequestableDatabase database) => IsAdministrator || Owns(database);

    /// <summary>
    /// Whether the caller may see <paramref name="database"/>: administrators see every database,
    /// other users those they could request, as the inventory shows them.
    /// </summary>
    public bool Sees(RequestableDatabase database)
        => IsAdministrator || (!database.IsRetired && (database.OwnerUsers.Count > 0 || database.OwnerGroups.Count > 0));
}
