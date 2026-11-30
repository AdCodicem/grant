using Grant.Inventory.Contracts;
using Grant.SharedKernel.Modules;

namespace Grant.Inventory.Features;

internal static class DatabaseRoutes
{
    public static string Database(DatabaseId id) => $"{ModuleEndpoints.ApiPrefix}/inventory/databases/{id}";
}
