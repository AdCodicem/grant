using AdCodicem.ValueObjects.EntityFrameworkCore;
using Grant.Audit.Domain;
using Grant.SharedKernel.Auditing;
using Microsoft.EntityFrameworkCore;

namespace Grant.Audit.Persistence;

/// <summary>The Audit module's data, in the <c>audit</c> schema.</summary>
public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    /// <summary>The schema the Audit module owns; no other module reads or writes it.</summary>
    public const string Schema = "audit";

    /// <summary>The chain's records.</summary>
    public DbSet<AuditRecord> Records => Set<AuditRecord>();

    /// <summary>Where the chain starts: one row.</summary>
    public DbSet<AuditAnchor> Anchor => Set<AuditAnchor>();

    /// <summary>How far each stream to a SIEM has gone: one row per stream.</summary>
    public DbSet<AuditStreamCursor> StreamCursors => Set<AuditStreamCursor>();

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        => configurationBuilder.ConfigureValueObjects(typeof(UserId).Assembly);

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AuditDbContext).Assembly);
    }
}
