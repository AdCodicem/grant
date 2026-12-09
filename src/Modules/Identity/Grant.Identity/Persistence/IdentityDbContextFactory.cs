using AdCodicem.ValueObjects.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Grant.Identity.Persistence;

/// <summary>
/// Builds the context for <c>dotnet ef migrations add</c> only. The connection
/// string is never opened: migrations are generated from the model.
/// </summary>
internal sealed class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql("Host=localhost;Database=grant", IdentityModule.ConfigureNpgsql)
            .UseValueObjectQueries()
            .Options;
        return new IdentityDbContext(options);
    }
}
