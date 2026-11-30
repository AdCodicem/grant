using Microsoft.EntityFrameworkCore;

namespace Grant.SharedKernel.Persistence;

/// <summary>A module's database schema, migrated once per release by the migration service.</summary>
public interface IModuleDatabase
{
    /// <summary>The PostgreSQL schema the module owns.</summary>
    string Schema { get; }

    /// <summary>Applies the module's pending migrations.</summary>
    Task MigrateAsync(CancellationToken cancellationToken);
}

/// <summary>Migrates the schema of one module's <typeparamref name="TContext"/>.</summary>
public sealed class ModuleDatabase<TContext>(TContext context, string schema) : IModuleDatabase
    where TContext : DbContext
{
    /// <inheritdoc />
    public string Schema => schema;

    /// <inheritdoc />
    public Task MigrateAsync(CancellationToken cancellationToken)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(() => context.Database.MigrateAsync(cancellationToken));
    }
}
