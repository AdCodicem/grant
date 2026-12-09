using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ChangeProfiles;

/// <summary>Replaces the access profiles a database offers.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Profiles">The profiles it offers from now on.</param>
public sealed record ChangeProfiles(DatabaseId Id, OfferedProfiles Profiles) : ICommand<ChangeProfilesOutcome>;

/// <summary>The profiles were replaced.</summary>
/// <param name="Profiles">The profiles, as stored.</param>
public sealed record ProfilesChanged(OfferedProfiles Profiles);

/// <summary>What changing the profiles did.</summary>
public union ChangeProfilesOutcome(ProfilesChanged, DatabaseNotFound, DatabaseRetired, DatabaseChangedConcurrently);

/// <summary>Handles <see cref="ChangeProfiles"/>.</summary>
public sealed class ChangeProfilesHandler(InventoryDbContext db) : ICommandHandler<ChangeProfiles, ChangeProfilesOutcome>
{
    /// <inheritdoc />
    public async ValueTask<ChangeProfilesOutcome> Handle(ChangeProfiles command, CancellationToken cancellationToken)
    {
        if (await db.Databases.FirstOrDefaultAsync(database => database.Id == command.Id, cancellationToken) is not { } database)
        {
            return new DatabaseNotFound();
        }

        if (database.IsRetired)
        {
            return new DatabaseRetired();
        }

        database.ChangeProfiles(command.Profiles);
        return await db.TrySaveAsync(cancellationToken) ? new ProfilesChanged(database.OfferedProfiles) : new DatabaseChangedConcurrently();
    }
}
