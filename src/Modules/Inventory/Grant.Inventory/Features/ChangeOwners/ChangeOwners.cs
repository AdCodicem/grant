using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ChangeOwners;

/// <summary>Replaces the owners of a database.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Owners">Its owners from now on.</param>
public sealed record ChangeOwners(DatabaseId Id, DatabaseOwners Owners) : ICommand<ChangeOwnersOutcome>;

/// <summary>The owners were replaced.</summary>
/// <param name="Owners">The owners, as stored.</param>
public sealed record OwnersChanged(DatabaseOwners Owners);

/// <summary>What changing the owners did.</summary>
public union ChangeOwnersOutcome(OwnersChanged, DatabaseNotFound, DatabaseRetired, DatabaseChangedConcurrently);

/// <summary>Handles <see cref="ChangeOwners"/>.</summary>
public sealed class ChangeOwnersHandler(InventoryDbContext db) : ICommandHandler<ChangeOwners, ChangeOwnersOutcome>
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

        database.ChangeOwners(command.Owners);
        return await db.TrySaveAsync(cancellationToken) ? new OwnersChanged(database.Owners) : new DatabaseChangedConcurrently();
    }
}
