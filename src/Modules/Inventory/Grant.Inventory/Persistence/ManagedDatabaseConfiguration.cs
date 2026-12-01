using Grant.Inventory.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Grant.Inventory.Persistence;

internal sealed class ManagedDatabaseConfiguration : IEntityTypeConfiguration<ManagedDatabase>
{
    public void Configure(EntityTypeBuilder<ManagedDatabase> builder)
    {
        builder.ToTable("databases");
        builder.HasKey(database => database.Id);
        builder.Property(database => database.Id).ValueGeneratedNever();
        builder.Property(database => database.Engine).HasConversion<string>().HasMaxLength(20);
        builder.Property(database => database.Hosting).HasConversion<string>().HasMaxLength(20);

        // A database belongs to a defined environment, which gives it its kind; an environment
        // that still holds databases cannot be removed.
        builder.HasOne<DeploymentEnvironment>()
            .WithMany()
            .HasForeignKey(database => database.Environment)
            .OnDelete(DeleteBehavior.Restrict);

        // One server endpoint and catalog is one database, whatever its display name.
        builder.HasIndex(database => new { database.Host, database.Port, database.Catalog }).IsUnique();
        builder.HasIndex(database => database.Environment);

        // PostgreSQL's system column: optimistic concurrency without a column of our own.
        builder.Property<uint>("xmin").IsRowVersion();
    }
}
