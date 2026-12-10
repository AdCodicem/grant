using AdCodicem.ValueObjects.EntityFrameworkCore;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Persistence;

/// <summary>The Inventory module's data, in the <c>inventory</c> schema.</summary>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    /// <summary>The schema the Inventory module owns; no other module reads or writes it.</summary>
    public const string Schema = "inventory";

    /// <summary>The registered databases.</summary>
    public DbSet<ManagedDatabase> Databases => Set<ManagedDatabase>();

    /// <summary>The environments databases belong to.</summary>
    public DbSet<DeploymentEnvironment> Environments => Set<DeploymentEnvironment>();

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ConfigureValueObjects(typeof(ManagedDatabase).Assembly);
        configurationBuilder.ConfigureValueObjects(typeof(DatabaseId).Assembly);
        configurationBuilder.ConfigureValueObjects(typeof(UserId).Assembly);
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
        modelBuilder.AddOutbox();
    }
}
