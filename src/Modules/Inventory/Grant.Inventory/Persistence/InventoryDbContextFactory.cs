using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Grant.Inventory.Persistence;

/// <summary>
/// Builds the context for <c>dotnet ef migrations add</c> only. The connection
/// string is never opened: migrations are generated from the model.
/// </summary>
internal sealed class InventoryDbContextFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    public InventoryDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql("Host=localhost;Database=grant", InventoryModule.ConfigureNpgsql)
            .Options;
        return new InventoryDbContext(options);
    }
}
