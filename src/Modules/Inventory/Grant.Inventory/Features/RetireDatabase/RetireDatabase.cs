using Grant.Inventory.Contracts;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.RetireDatabase;

/// <summary>Retires a database: it stays in the inventory, accepts no change and no new request.</summary>
/// <param name="Id">The database's identifier.</param>
public sealed record RetireDatabase(DatabaseId Id) : ICommand<RetireDatabaseOutcome>;

/// <summary>The database is now retired.</summary>
/// <param name="RetiredAt">When.</param>
public sealed record DatabaseRetiredNow(DateTimeOffset RetiredAt);

/// <summary>What retiring a database did.</summary>
public union RetireDatabaseOutcome(DatabaseRetiredNow, DatabaseNotFound, DatabaseRetired, DatabaseChangedConcurrently);

/// <summary>Handles <see cref="RetireDatabase"/>.</summary>
public sealed class RetireDatabaseHandler(InventoryDbContext db, TimeProvider timeProvider)
    : ICommandHandler<RetireDatabase, RetireDatabaseOutcome>
{
    /// <inheritdoc />
    public async ValueTask<RetireDatabaseOutcome> Handle(RetireDatabase command, CancellationToken cancellationToken)
    {
        if (await db.Databases.FirstOrDefaultAsync(database => database.Id == command.Id, cancellationToken) is not { } database)
        {
            return new DatabaseNotFound();
        }

        if (database.IsRetired)
        {
            return new DatabaseRetired();
        }

        var now = timeProvider.GetUtcNow();
        database.Retire(now);
        return await db.TrySaveAsync(cancellationToken) ? new DatabaseRetiredNow(now) : new DatabaseChangedConcurrently();
    }
}
