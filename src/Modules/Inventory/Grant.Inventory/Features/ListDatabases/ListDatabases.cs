using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ListDatabases;

/// <summary>Lists the registered databases by name, optionally those of one environment only.</summary>
/// <param name="Environment">Only the databases of this environment, when set.</param>
public sealed record ListDatabases(EnvironmentName? Environment) : IQuery<IReadOnlyList<DatabaseSummary>>;

/// <summary>A registered database, as listed.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="Engine">The engine.</param>
/// <param name="Environment">The environment.</param>
public sealed record DatabaseSummary(DatabaseId Id, DatabaseName Name, DatabaseEngine Engine, EnvironmentName Environment);

/// <summary>Handles <see cref="ListDatabases"/>.</summary>
public sealed class ListDatabasesHandler(InventoryDbContext db) : IQueryHandler<ListDatabases, IReadOnlyList<DatabaseSummary>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DatabaseSummary>> Handle(ListDatabases query, CancellationToken cancellationToken)
    {
        var databases = db.Databases.AsNoTracking();
        if (query.Environment is { } environment)
        {
            databases = databases.Where(database => database.Environment == environment);
        }

        return await databases
            .OrderBy(database => database.Name)
            .Select(database => new DatabaseSummary(database.Id, database.Name, database.Engine, database.Environment))
            .ToListAsync(cancellationToken);
    }
}
