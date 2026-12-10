using Grant.Inventory.Contracts;
using Grant.Inventory.Persistence;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.RetireDatabase;

/// <summary>Retires a database: it stays in the inventory, accepts no change and no new request.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Version">The version the retirement was decided from, or <see langword="null"/> when the client named none.</param>
public sealed record RetireDatabase(DatabaseId Id, ResourceVersion? Version) : ICommand<RetireDatabaseOutcome>;

/// <summary>The database is now retired.</summary>
/// <param name="RetiredAt">When.</param>
/// <param name="Version">Its version from now on.</param>
public sealed record DatabaseRetiredNow(DateTimeOffset RetiredAt, ResourceVersion Version);

/// <summary>What retiring a database did.</summary>
public union RetireDatabaseOutcome(DatabaseRetiredNow, DatabaseNotFound, DatabaseRetired, VersionRequired, VersionStale);

/// <summary>Handles <see cref="RetireDatabase"/>.</summary>
public sealed class RetireDatabaseHandler(InventoryDbContext db, ICurrentActor actor, TimeProvider timeProvider)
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

        if (command.Version is not { } expected)
        {
            return new VersionRequired();
        }

        if (expected != db.VersionOf(database))
        {
            return new VersionStale();
        }

        var change = InventoryChange.Now(actor, timeProvider);
        database.Retire(change);
        return await db.TrySaveAsync(cancellationToken) ? new DatabaseRetiredNow(change.At, db.VersionOf(database)) : new VersionStale();
    }
}
