using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.RequestableDatabases;

/// <summary>Answers the Access module's <see cref="GetRequestableDatabase"/>.</summary>
public sealed class GetRequestableDatabaseHandler(InventoryDbContext db) : IQueryHandler<GetRequestableDatabase, RequestableDatabase?>
{
    /// <inheritdoc />
    public async ValueTask<RequestableDatabase?> Handle(GetRequestableDatabase query, CancellationToken cancellationToken)
        => await db.Databases
            .AsNoTracking()
            .Where(database => database.Id == query.Id)
            .ToRequestable(db)
            .FirstOrDefaultAsync(cancellationToken);
}

/// <summary>Answers the Access module's <see cref="ListRequestableDatabases"/>.</summary>
public sealed class ListRequestableDatabasesHandler(InventoryDbContext db)
    : IQueryHandler<ListRequestableDatabases, IReadOnlyList<RequestableDatabase>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestableDatabase>> Handle(ListRequestableDatabases query, CancellationToken cancellationToken)
    {
        if (query.Ids.Count == 0)
        {
            return [];
        }

        DatabaseId[] ids = [.. query.Ids.Distinct()];
        return await db.Databases
            .AsNoTracking()
            .Where(database => ids.Contains(database.Id))
            .ToRequestable(db)
            .ToListAsync(cancellationToken);
    }
}

/// <summary>Answers the Access module's <see cref="ListOwnedDatabases"/>.</summary>
public sealed class ListOwnedDatabasesHandler(InventoryDbContext db)
    : IQueryHandler<ListOwnedDatabases, IReadOnlyList<RequestableDatabase>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestableDatabase>> Handle(ListOwnedDatabases query, CancellationToken cancellationToken)
    {
        var groups = query.Groups.Distinct().ToArray();
        return await db.Databases
            .AsNoTracking()
            .Where(database => database.RetiredAt == null
                && (database.OwnerUsers.Contains(query.User) || database.OwnerGroups.Any(group => groups.Contains(group))))
            .OrderBy(database => database.Name)
            .ThenBy(database => database.Id)
            .ToRequestable(db)
            .ToListAsync(cancellationToken);
    }
}

/// <summary>Answers the Access module's <see cref="ListGovernedDatabasesOfKind"/>.</summary>
public sealed class ListGovernedDatabasesOfKindHandler(InventoryDbContext db)
    : IQueryHandler<ListGovernedDatabasesOfKind, IReadOnlyList<RequestableDatabase>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestableDatabase>> Handle(ListGovernedDatabasesOfKind query, CancellationToken cancellationToken)
        => await db.Databases
            .AsNoTracking()
            .Where(database => database.RetiredAt == null
                && db.Environments.Any(environment => environment.Name == database.Environment && environment.Kind == query.Kind))
            .ToRequestable(db)
            .ToListAsync(cancellationToken);
}

/// <summary>Answers the Access module's <see cref="ListGovernedDatabasesInEnvironment"/>.</summary>
public sealed class ListGovernedDatabasesInEnvironmentHandler(InventoryDbContext db)
    : IQueryHandler<ListGovernedDatabasesInEnvironment, IReadOnlyList<RequestableDatabase>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RequestableDatabase>> Handle(ListGovernedDatabasesInEnvironment query, CancellationToken cancellationToken)
    {
        if (!EnvironmentName.TryCreate(query.Environment, out var environment))
        {
            return [];
        }

        return await db.Databases
            .AsNoTracking()
            .Where(database => database.RetiredAt == null && database.Environment == environment)
            .ToRequestable(db)
            .ToListAsync(cancellationToken);
    }
}

internal static class RequestableProjection
{
    public static IQueryable<RequestableDatabase> ToRequestable(this IQueryable<ManagedDatabase> databases, InventoryDbContext db)
        => databases.Join(db.Environments, database => database.Environment, environment => environment.Name, (database, environment) => new RequestableDatabase(
            database.Id,
            database.Name.Value,
            database.Engine,
            environment.Kind,
            database.OwnerUsers,
            database.OwnerGroups,
            database.Profiles,
            database.RetiredAt != null));
}
