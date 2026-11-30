using Grant.Inventory.Domain;

namespace Grant.Inventory.Features;

/// <summary>
/// Which databases a user sees. Inventory administrators see every database, retired ones
/// included; other users see the databases they could request: governed and owned.
/// </summary>
internal static class DatabaseVisibility
{
    public static IQueryable<ManagedDatabase> VisibleTo(this IQueryable<ManagedDatabase> databases, bool administrator)
        => administrator
            ? databases
            : databases.Where(database => database.RetiredAt == null && (database.OwnerUsers.Count > 0 || database.OwnerGroups.Count > 0));
}
