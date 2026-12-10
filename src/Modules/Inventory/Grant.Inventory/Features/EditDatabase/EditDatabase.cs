using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Features.RegisterDatabase;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Inventory.Features.EditDatabase;

/// <summary>Changes the attributes of a governed database, all but its engine.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="Environment">The environment it belongs to, already defined.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="ConnectionSecret">The secret that holds Grant's credential for the server, or <see langword="null"/>.</param>
/// <param name="Version">The version the change was made from, or <see langword="null"/> when the client named none.</param>
public sealed record EditDatabase(
    DatabaseId Id,
    DatabaseName Name,
    EnvironmentName Environment,
    DatabaseHosting Hosting,
    HostName Host,
    PortNumber Port,
    CatalogName Catalog,
    SecretName? ConnectionSecret,
    ResourceVersion? Version) : ICommand<EditDatabaseOutcome>;

/// <summary>The database's attributes were changed.</summary>
/// <param name="Version">Its version from now on.</param>
public sealed record DatabaseEdited(ResourceVersion Version);

/// <summary>What editing a database did.</summary>
public union EditDatabaseOutcome(
    DatabaseEdited,
    DatabaseNotFound,
    DatabaseRetired,
    VersionRequired,
    VersionStale,
    DatabaseAlreadyRegistered,
    EnvironmentNotDefined);

/// <summary>Handles <see cref="EditDatabase"/>.</summary>
public sealed class EditDatabaseHandler(InventoryDbContext db, ICurrentActor actor, TimeProvider timeProvider) : ICommandHandler<EditDatabase, EditDatabaseOutcome>
{
    /// <inheritdoc />
    public async ValueTask<EditDatabaseOutcome> Handle(EditDatabase command, CancellationToken cancellationToken)
    {
        if (await db.Databases.FirstOrDefaultAsync(database => database.Id == command.Id, cancellationToken) is not { } database)
        {
            return new DatabaseNotFound();
        }

        if (database.IsRetired)
        {
            return new DatabaseRetired();
        }

        if (command.Version is not { } expected)
        {
            return new VersionRequired();
        }

        if (expected != db.VersionOf(database))
        {
            return new VersionStale();
        }

        if (await FindOtherAsync(command, cancellationToken) is { } other)
        {
            return new DatabaseAlreadyRegistered(other);
        }

        var environments = await db.Environments
            .AsNoTracking()
            .Where(environment => environment.Name == command.Environment || environment.Name == database.Environment)
            .ToListAsync(cancellationToken);
        if (environments.Find(environment => environment.Name == command.Environment) is not { } target)
        {
            return new EnvironmentNotDefined(command.Environment);
        }

        // An environment is never deleted, so the database's own is always there.
        var current = environments.Single(environment => environment.Name == database.Environment);
        database.Edit(
            command.Name,
            current,
            target,
            command.Hosting,
            command.Host,
            command.Port,
            command.Catalog,
            command.ConnectionSecret,
            InventoryChange.Now(actor, timeProvider));
        try
        {
            return await db.TrySaveAsync(cancellationToken) ? new DatabaseEdited(db.VersionOf(database)) : new VersionStale();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another database took the endpoint concurrently, between the check above and this update;
            // when none holds it any more, the inventory changed under the edit: read it again.
            db.ChangeTracker.Clear();
            return await FindOtherAsync(command, cancellationToken) is { } concurrent
                ? new DatabaseAlreadyRegistered(concurrent)
                : new VersionStale();
        }
    }

    private Task<DatabaseId?> FindOtherAsync(EditDatabase command, CancellationToken cancellationToken)
        => db.Databases
            .AsNoTracking()
            .Where(database => database.Id != command.Id && database.RetiredAt == null
                && database.Host == command.Host && database.Port == command.Port && database.Catalog == command.Catalog)
            .Select(database => (DatabaseId?)database.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
