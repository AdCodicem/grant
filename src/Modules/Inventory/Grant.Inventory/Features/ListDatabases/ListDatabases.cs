using System.Text.Json.Serialization;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Grant.Inventory.Features.ListDatabases;

/// <summary>Whether a database is governed or retired.</summary>
public enum DatabaseStatus
{
    /// <summary>Governed: it can be changed and requested.</summary>
    [JsonStringEnumMemberName("active")]
    Active = 1,

    /// <summary>Retired: kept for the audit trail, listed apart.</summary>
    [JsonStringEnumMemberName("retired")]
    Retired = 2,
}

/// <summary>Lists the registered databases the reader may see, by name, optionally filtered.</summary>
/// <param name="Status">Governed or retired databases.</param>
/// <param name="Environment">Only the databases of this environment, when set.</param>
/// <param name="Kind">Only the databases whose environment is of this kind, when set.</param>
/// <param name="Administrator">Whether the reader is an inventory administrator, who sees every database.</param>
public sealed record ListDatabases(DatabaseStatus Status, EnvironmentName? Environment, EnvironmentKind? Kind, bool Administrator)
    : IQuery<IReadOnlyList<DatabaseSummary>>;

/// <summary>A registered database, as listed.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="Engine">The engine.</param>
/// <param name="Environment">The environment.</param>
/// <param name="EnvironmentKind">The environment's kind.</param>
/// <param name="Hosting">Who runs the server.</param>
/// <param name="Owners">Who answers for it.</param>
/// <param name="Profiles">The access profiles it offers, in their order.</param>
/// <param name="RetiredAt">When it was retired, or <see langword="null"/> while it is governed.</param>
/// <param name="Version">Its version, which a change of it sends back in <c>If-Match</c>.</param>
public sealed record DatabaseSummary(
    DatabaseId Id,
    DatabaseName Name,
    DatabaseEngine Engine,
    EnvironmentName Environment,
    EnvironmentKind EnvironmentKind,
    DatabaseHosting Hosting,
    OwnersPayload Owners,
    IReadOnlyList<AccessProfile> Profiles,
    DateTimeOffset? RetiredAt,
    ResourceVersion Version);

/// <summary>Handles <see cref="ListDatabases"/>.</summary>
public sealed class ListDatabasesHandler(InventoryDbContext db) : IQueryHandler<ListDatabases, IReadOnlyList<DatabaseSummary>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DatabaseSummary>> Handle(ListDatabases query, CancellationToken cancellationToken)
    {
        var visible = db.Databases.AsNoTracking().VisibleTo(query.Administrator);
        visible = query.Status == DatabaseStatus.Retired
            ? visible.Where(database => database.RetiredAt != null)
            : visible.Where(database => database.RetiredAt == null);
        if (query.Environment is { } name)
        {
            visible = visible.Where(database => database.Environment == name);
        }

        var databases = visible.Join(
            db.Environments,
            database => database.Environment,
            environment => environment.Name,
            (database, environment) => new { database, environment });
        if (query.Kind is { } kind)
        {
            databases = databases.Where(row => row.environment.Kind == kind);
        }

        return await databases
            .OrderBy(row => row.database.Name)
            .ThenBy(row => row.database.Id)
            .Select(row => new DatabaseSummary(
                row.database.Id,
                row.database.Name,
                row.database.Engine,
                row.database.Environment,
                row.environment.Kind,
                row.database.Hosting,
                new OwnersPayload(row.database.OwnerUsers, row.database.OwnerGroups),
                row.database.Profiles,
                row.database.RetiredAt,
                ResourceVersion.FromRowVersion(EF.Property<uint>(row.database, RowVersions.PropertyName))))
            .ToListAsync(cancellationToken);
    }
}
