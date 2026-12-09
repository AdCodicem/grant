using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Grant.Access.Persistence;

/// <summary>
/// Builds the context for <c>dotnet ef migrations add</c> only. The connection
/// string is never opened: migrations are generated from the model.
/// </summary>
internal sealed class AccessDbContextFactory : IDesignTimeDbContextFactory<AccessDbContext>
{
    public AccessDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AccessDbContext>()
            .UseNpgsql("Host=localhost;Database=grant", AccessModule.ConfigureNpgsql)
            .Options;
        return new AccessDbContext(options);
    }
}
