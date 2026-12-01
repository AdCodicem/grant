using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ListDatabases;

/// <summary>Lists the registered databases by name, optionally filtered.</summary>
/// <param name="Environment">Only the databases of this environment, when set.</param>
/// <param name="Kind">Only the databases whose environment is of this kind, when set.</param>
public sealed record ListDatabases(EnvironmentName? Environment, EnvironmentKind? Kind) : IQuery<IReadOnlyList<DatabaseSummary>>;

/// <summary>A registered database, as listed.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="Engine">The engine.</param>
/// <param name="Environment">The environment.</param>
/// <param name="EnvironmentKind">The environment's kind.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Owners">Who answers for it.</param>
public sealed record DatabaseSummary(
    DatabaseId Id,
    DatabaseName Name,
    DatabaseEngine Engine,
    EnvironmentName Environment,
    EnvironmentKind EnvironmentKind,
    DatabaseHosting Hosting,
    OwnersPayload Owners);

/// <summary>Handles <see cref="ListDatabases"/>.</summary>
public sealed class ListDatabasesHandler(InventoryDbContext db) : IQueryHandler<ListDatabases, IReadOnlyList<DatabaseSummary>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DatabaseSummary>> Handle(ListDatabases query, CancellationToken cancellationToken)
    {
        var databases = db.Databases
            .AsNoTracking()
            .Join(db.Environments, database => database.Environment, environment => environment.Name, (database, environment) => new { database, environment });
        if (query.Environment is { } name)
        {
            databases = databases.Where(row => row.database.Environment == name);
        }

        if (query.Kind is { } kind)
        {
            databases = databases.Where(row => row.environment.Kind == kind);
        }

        return await databases
            .OrderBy(row => row.database.Name)
            .Select(row => new DatabaseSummary(
                row.database.Id,
                row.database.Name,
                row.database.Engine,
                row.database.Environment,
                row.environment.Kind,
                row.database.Hosting,
                new OwnersPayload(row.database.OwnerUsers, row.database.OwnerGroups)))
            .ToListAsync(cancellationToken);
    }
}
