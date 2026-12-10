using AdCodicem.ValueObjects.EntityFrameworkCore;
using Grant.Access.Domain;
using Grant.Identity.Contracts;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Grant.Access.Persistence;

/// <summary>The Access module's data, in the <c>access</c> schema.</summary>
public sealed class AccessDbContext(DbContextOptions<AccessDbContext> options) : DbContext(options)
{
    /// <summary>The schema the Access module owns; no other module reads or writes it.</summary>
    public const string Schema = "access";

    /// <summary>The environment kinds' policies that replaced their defaults.</summary>
    public DbSet<KindPolicy> KindPolicies => Set<KindPolicy>();

    /// <summary>The databases' own policies.</summary>
    public DbSet<DatabasePolicy> DatabasePolicies => Set<DatabasePolicy>();

    /// <summary>The access requests, and the grants they became.</summary>
    public DbSet<AccessRequest> Requests => Set<AccessRequest>();

    /// <summary>The requests' histories.</summary>
    public DbSet<RequestEvent> RequestEvents => Set<RequestEvent>();

    /// <summary>The outbox: what happened, for the people and automations that hear of it.</summary>
    public DbSet<Notification> Notifications => Set<Notification>();

    /// <summary>The notifications' messages, each sent at least once.</summary>
    public DbSet<Delivery> Deliveries => Set<Delivery>();

    /// <summary>The other modules' integration events Access already reacted to.</summary>
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ConfigureValueObjects(typeof(AccessDbContext).Assembly);
        configurationBuilder.ConfigureValueObjects(typeof(DatabaseId).Assembly);
        configurationBuilder.ConfigureValueObjects(typeof(UserId).Assembly);
        configurationBuilder.ConfigureValueObjects(typeof(EmailAddress).Assembly);
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AccessDbContext).Assembly);
        modelBuilder.AddOutbox();
    }
}
