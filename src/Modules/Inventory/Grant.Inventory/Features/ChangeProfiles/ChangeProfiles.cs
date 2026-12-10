using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ChangeProfiles;

/// <summary>Replaces the access profiles a database offers.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Profiles">The profiles it offers from now on.</param>
/// <param name="Version">The version the change was made from, or <see langword="null"/> when the client named none.</param>
public sealed record ChangeProfiles(DatabaseId Id, OfferedProfiles Profiles, ResourceVersion? Version) : ICommand<ChangeProfilesOutcome>;

/// <summary>The profiles were replaced.</summary>
/// <param name="Profiles">The profiles, as stored.</param>
/// <param name="Version">The database's version from now on.</param>
public sealed record ProfilesChanged(OfferedProfiles Profiles, ResourceVersion Version);

/// <summary>What changing the profiles did.</summary>
public union ChangeProfilesOutcome(ProfilesChanged, DatabaseNotFound, DatabaseRetired, VersionRequired, VersionStale);

/// <summary>Handles <see cref="ChangeProfiles"/>.</summary>
public sealed class ChangeProfilesHandler(InventoryDbContext db, ICurrentActor actor, TimeProvider timeProvider) : ICommandHandler<ChangeProfiles, ChangeProfilesOutcome>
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

        if (command.Version is not { } expected)
        {
            return new VersionRequired();
        }

        if (expected != db.VersionOf(database))
        {
            return new VersionStale();
        }

        database.ChangeProfiles(command.Profiles, InventoryChange.Now(actor, timeProvider));
        return await db.TrySaveAsync(cancellationToken)
            ? new ProfilesChanged(database.OfferedProfiles, db.VersionOf(database))
            : new VersionStale();
    }
}
