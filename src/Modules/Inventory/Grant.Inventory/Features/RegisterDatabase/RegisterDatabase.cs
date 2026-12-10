using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Inventory.Features.RegisterDatabase;

/// <summary>Registers a database in the inventory.</summary>
/// <param name="Name">The display name.</param>
/// <param name="Engine">The engine that runs the database.</param>
/// <param name="Environment">The environment it belongs to, already defined.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="ConnectionSecret">The secret that holds Grant's credential for the server, when known.</param>
/// <param name="Owners">Who answers for it; may be none yet, but then it cannot be requested.</param>
/// <param name="Profiles">The access profiles it offers.</param>
public sealed record RegisterDatabase(
    DatabaseName Name,
    DatabaseEngine Engine,
    EnvironmentName Environment,
    DatabaseHosting Hosting,
    HostName Host,
    PortNumber Port,
    CatalogName Catalog,
    SecretName? ConnectionSecret,
    DatabaseOwners Owners,
    OfferedProfiles Profiles) : ICommand<RegisterDatabaseOutcome>;

/// <summary>The database was registered.</summary>
/// <param name="Id">Its new identifier.</param>
public sealed record DatabaseRegistered(DatabaseId Id);

/// <summary>The same server endpoint and catalog is already registered and not retired.</summary>
/// <param name="ExistingId">The identifier of the database already registered.</param>
public sealed record DatabaseAlreadyRegistered(DatabaseId ExistingId);

/// <summary>The environment named is not defined: an administrator defines it first.</summary>
/// <param name="Environment">The environment named.</param>
public sealed record EnvironmentNotDefined(EnvironmentName Environment);

/// <summary>What registering a database did.</summary>
public union RegisterDatabaseOutcome(DatabaseRegistered, DatabaseAlreadyRegistered, EnvironmentNotDefined);

/// <summary>Handles <see cref="RegisterDatabase"/>.</summary>
public sealed class RegisterDatabaseHandler(InventoryDbContext db, ICurrentActor actor, TimeProvider timeProvider)
    : ICommandHandler<RegisterDatabase, RegisterDatabaseOutcome>
{
    /// <inheritdoc />
    public async ValueTask<RegisterDatabaseOutcome> Handle(RegisterDatabase command, CancellationToken cancellationToken)
    {
        if (await FindExistingAsync(command, cancellationToken) is { } existing)
        {
            return new DatabaseAlreadyRegistered(existing);
        }

        if (await db.Environments.AsNoTracking().FirstOrDefaultAsync(environment => environment.Name == command.Environment, cancellationToken) is not { } environment)
        {
            return new EnvironmentNotDefined(command.Environment);
        }

        var change = InventoryChange.Now(actor, timeProvider);
        var database = ManagedDatabase.Register(
            DatabaseId.New(change.At),
            command.Name,
            command.Engine,
            environment,
            command.Hosting,
            command.Host,
            command.Port,
            command.Catalog,
            command.ConnectionSecret,
            command.Owners,
            command.Profiles,
            change);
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
            .Where(database => database.RetiredAt == null
                && database.Host == command.Host && database.Port == command.Port && database.Catalog == command.Catalog)
            .Select(database => (DatabaseId?)database.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
