using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ChangeOwners;

/// <summary>Replaces the owners of a database.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Owners">Its owners from now on.</param>
/// <param name="Version">The version the change was made from, or <see langword="null"/> when the client named none.</param>
public sealed record ChangeOwners(DatabaseId Id, DatabaseOwners Owners, ResourceVersion? Version) : ICommand<ChangeOwnersOutcome>;

/// <summary>The owners were replaced.</summary>
/// <param name="Owners">The owners, as stored.</param>
/// <param name="Version">The database's version from now on.</param>
public sealed record OwnersChanged(DatabaseOwners Owners, ResourceVersion Version);

/// <summary>What changing the owners did.</summary>
public union ChangeOwnersOutcome(OwnersChanged, DatabaseNotFound, DatabaseRetired, VersionRequired, VersionStale);

/// <summary>Handles <see cref="ChangeOwners"/>.</summary>
public sealed class ChangeOwnersHandler(InventoryDbContext db, ICurrentActor actor, TimeProvider timeProvider) : ICommandHandler<ChangeOwners, ChangeOwnersOutcome>
{
    /// <inheritdoc />
    public async ValueTask<ChangeOwnersOutcome> Handle(ChangeOwners command, CancellationToken cancellationToken)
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

        database.ChangeOwners(command.Owners, InventoryChange.Now(actor, timeProvider));
        return await db.TrySaveAsync(cancellationToken) ? new OwnersChanged(database.Owners, db.VersionOf(database)) : new VersionStale();
    }
}
