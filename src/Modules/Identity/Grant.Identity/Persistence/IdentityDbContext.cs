using AdCodicem.ValueObjects.EntityFrameworkCore;
using Grant.Identity.Contracts;
using Grant.Identity.Domain;
using Grant.SharedKernel.Auditing;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Grant.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Grant.Identity.Persistence;

/// <summary>
/// The Identity module's data, in the <c>identity</c> schema: the people Grant knows and the Data
/// Protection keys that encrypt their sessions. No audit interceptor: nothing here is changed by a
/// user's request (people are recorded while they sign in, keys are made by the framework, both
/// before a request has a signed-in user).
/// </summary>
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>The schema the Identity module owns; no other module reads or writes it.</summary>
    public const string Schema = "identity";

    /// <summary>The people who signed in.</summary>
    public DbSet<Person> People => Set<Person>();

    /// <summary>The Data Protection key ring, each key encrypted with the configured certificate.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ConfigureValueObjects(typeof(EmailAddress).Assembly);
        configurationBuilder.ConfigureValueObjects(typeof(UserId).Assembly);
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
        modelBuilder.AddOutbox();
    }
}
