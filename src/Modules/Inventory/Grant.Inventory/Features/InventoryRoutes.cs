using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Modules;

namespace Grant.Inventory.Features;

internal static class InventoryRoutes
{
    private const string Prefix = $"{ModuleEndpoints.ApiPrefix}/inventory";

    public static string Database(DatabaseId id) => $"{Prefix}/databases/{id}";

    public static string Environment(EnvironmentName name) => $"{Prefix}/environments/{name}";
}
