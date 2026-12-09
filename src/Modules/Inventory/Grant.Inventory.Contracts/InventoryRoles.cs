namespace Grant.Inventory.Contracts;

/// <summary>The roles of the identity provider that Inventory reads.</summary>
public static class InventoryRoles
{
    /// <summary>
    /// Inventory administrators: they define environments, register and change databases, and set
    /// the environment kinds' approval policies.
    /// </summary>
    public const string Administrator = "grant-inventory-admin";
}
