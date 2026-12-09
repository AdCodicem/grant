using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.GetDatabase;

/// <summary>Reads one registered database, if the reader may see it.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Administrator">Whether the reader is an inventory administrator, who sees every database.</param>
public sealed record GetDatabase(DatabaseId Id, bool Administrator) : IQuery<DatabaseDetails?>;

/// <summary>A registered database, with who registered and last changed it.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="Engine">The engine.</param>
/// <param name="Environment">The environment.</param>
/// <param name="EnvironmentKind">The environment's kind.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Host">The server's DNS name or IP address.</param>
/// <param name="Port">The server's port.</param>
/// <param name="Catalog">The database's name on its server.</param>
/// <param name="ConnectionSecret">The secret that holds Grant's credential for the server; its name only.</param>
/// <param name="Owners">Who answers for it.</param>
/// <param name="Profiles">The access profiles it offers, in their order.</param>
/// <param name="RetiredAt">When it was retired, or <see langword="null"/> while it is governed.</param>
/// <param name="CreatedBy">Who registered it.</param>
/// <param name="CreatedAt">When it was registered.</param>
/// <param name="ModifiedBy">Who changed it last.</param>
/// <param name="ModifiedAt">When it was changed last.</param>
/// <param name="Version">Its version, which a change of it sends back in <c>If-Match</c>.</param>
public sealed record DatabaseDetails(
    DatabaseId Id,
    DatabaseName Name,
    DatabaseEngine Engine,
    EnvironmentName Environment,
    EnvironmentKind EnvironmentKind,
    DatabaseHosting Hosting,
    HostName Host,
    PortNumber Port,
    CatalogName Catalog,
    SecretName? ConnectionSecret,
    OwnersPayload Owners,
    IReadOnlyList<AccessProfile> Profiles,
    DateTimeOffset? RetiredAt,
    UserId CreatedBy,
    DateTimeOffset CreatedAt,
    UserId ModifiedBy,
    DateTimeOffset ModifiedAt,
    ResourceVersion Version);

/// <summary>Handles <see cref="GetDatabase"/>.</summary>
public sealed class GetDatabaseHandler(InventoryDbContext db) : IQueryHandler<GetDatabase, DatabaseDetails?>
{
    /// <inheritdoc />
    public async ValueTask<DatabaseDetails?> Handle(GetDatabase query, CancellationToken cancellationToken)
        => await db.Databases
            .AsNoTracking()
            .Where(database => database.Id == query.Id)
            .VisibleTo(query.Administrator)
            .Join(db.Environments, database => database.Environment, environment => environment.Name, (database, environment) => new DatabaseDetails(
                database.Id,
                database.Name,
                database.Engine,
                database.Environment,
                environment.Kind,
                database.Hosting,
                database.Host,
                database.Port,
                database.Catalog,
                database.ConnectionSecret,
                new OwnersPayload(database.OwnerUsers, database.OwnerGroups),
                database.Profiles,
                database.RetiredAt,
                database.CreatedBy,
                database.CreatedAt,
                database.ModifiedBy,
                database.ModifiedAt,
                ResourceVersion.FromRowVersion(EF.Property<uint>(database, RowVersions.PropertyName))))
            .FirstOrDefaultAsync(cancellationToken);
}
