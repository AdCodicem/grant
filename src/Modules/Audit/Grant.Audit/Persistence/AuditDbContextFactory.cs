using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Grant.Audit.Persistence;

/// <summary>
/// Builds the context for <c>dotnet ef migrations add</c> only. The connection
/// string is never opened: migrations are generated from the model.
/// </summary>
internal sealed class AuditDbContextFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    public AuditDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql("Host=localhost;Database=grant", AuditModule.ConfigureNpgsql)
            .Options;
        return new AuditDbContext(options);
    }
}
