using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Inventory.Features.RegisterDatabase;

/// <summary>Registers a database in the inventory.</summary>
/// <param name="Name">The display name.</param>
/// <param name="Engine">The engine that runs the database.</param>
/// <param name="Environment">The environment it belongs to.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
public sealed record RegisterDatabase(
    DatabaseName Name,
    DatabaseEngine Engine,
    EnvironmentName Environment,
    HostName Host,
    PortNumber Port,
    CatalogName Catalog) : ICommand<RegisterDatabaseOutcome>;

/// <summary>The database was registered.</summary>
/// <param name="Id">Its new identifier.</param>
public sealed record DatabaseRegistered(DatabaseId Id);

/// <summary>The same server endpoint and catalog is already registered.</summary>
/// <param name="ExistingId">The identifier of the database already registered.</param>
public sealed record DatabaseAlreadyRegistered(DatabaseId ExistingId);

/// <summary>What registering a database did.</summary>
public union RegisterDatabaseOutcome(DatabaseRegistered, DatabaseAlreadyRegistered);

/// <summary>Handles <see cref="RegisterDatabase"/>.</summary>
public sealed class RegisterDatabaseHandler(InventoryDbContext db, TimeProvider timeProvider)
    : ICommandHandler<RegisterDatabase, RegisterDatabaseOutcome>
{
    /// <inheritdoc />
    public async ValueTask<RegisterDatabaseOutcome> Handle(RegisterDatabase command, CancellationToken cancellationToken)
    {
        if (await FindExistingAsync(command, cancellationToken) is { } existing)
        {
            return new DatabaseAlreadyRegistered(existing);
        }

        var database = ManagedDatabase.Register(
            DatabaseId.New(timeProvider.GetUtcNow()),
            command.Name,
            command.Engine,
            command.Environment,
            command.Host,
            command.Port,
            command.Catalog);
        db.Databases.Add(database);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Registered concurrently, between the check above and this insert.
            db.ChangeTracker.Clear();
            var concurrent = await FindExistingAsync(command, cancellationToken)
                ?? throw new InvalidOperationException("The unique index refused the database, but no row matches it.", exception);
            return new DatabaseAlreadyRegistered(concurrent);
        }

        return new DatabaseRegistered(database.Id);
    }

    private Task<DatabaseId?> FindExistingAsync(RegisterDatabase command, CancellationToken cancellationToken)
        => db.Databases
            .AsNoTracking()
            .Where(database => database.Host == command.Host && database.Port == command.Port && database.Catalog == command.Catalog)
            .Select(database => (DatabaseId?)database.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
