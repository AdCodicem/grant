using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.Inventory.Domain;

/// <summary>A database whose access Grant governs.</summary>
public sealed class ManagedDatabase : IAuditable
{
    private ManagedDatabase(
        DatabaseId id,
        DatabaseName name,
        DatabaseEngine engine,
        EnvironmentName environment,
        DatabaseHosting hosting,
        HostName host,
        PortNumber port,
        CatalogName catalog,
        DatabaseOwners owners)
    {
        Id = id;
        Name = name;
        Engine = engine;
        Environment = environment;
        Hosting = hosting;
        Host = host;
        Port = port;
        Catalog = catalog;
        OwnerUsers = owners.Users;
        OwnerGroups = owners.Groups;
    }

    // For EF Core: it sets the owners' columns itself.
    private ManagedDatabase()
    {
    }

    /// <summary>The database's identifier.</summary>
    public DatabaseId Id { get; private set; }

    /// <summary>The display name.</summary>
    public DatabaseName Name { get; private set; }

    /// <summary>The engine that runs the database.</summary>
    public DatabaseEngine Engine { get; private set; }

    /// <summary>The environment the database belongs to; its kind is the environment's.</summary>
    public EnvironmentName Environment { get; private set; }

    /// <summary>Who runs the server: the organization itself or a cloud service.</summary>
    public DatabaseHosting Hosting { get; private set; }

    /// <summary>The server's DNS name or IP address.</summary>
    public HostName Host { get; private set; }

    /// <summary>The server's port.</summary>
    public PortNumber Port { get; private set; }

    /// <summary>The database's name on its server.</summary>
    public CatalogName Catalog { get; private set; }

    /// <summary>The users who own the database, as stored.</summary>
    public IReadOnlyList<UserId> OwnerUsers { get; private set; } = [];

    /// <summary>The groups who own the database, as stored.</summary>
    public IReadOnlyList<GroupName> OwnerGroups { get; private set; } = [];

    /// <summary>The database's owners.</summary>
    public DatabaseOwners Owners => DatabaseOwners.Create(OwnerUsers, OwnerGroups);

    /// <inheritdoc />
    public UserId CreatedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public UserId ModifiedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset ModifiedAt { get; private set; }

    /// <summary>Registers a database in the inventory.</summary>
    public static ManagedDatabase Register(
        DatabaseId id,
        DatabaseName name,
        DatabaseEngine engine,
        EnvironmentName environment,
        DatabaseHosting hosting,
        HostName host,
        PortNumber port,
        CatalogName catalog,
        DatabaseOwners owners)
    {
        if (!Enum.IsDefined(engine))
        {
            throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown database engine.");
        }

        if (!Enum.IsDefined(hosting))
        {
            throw new ArgumentOutOfRangeException(nameof(hosting), hosting, "Unknown database hosting.");
        }

        return new ManagedDatabase(id, name, engine, environment, hosting, host, port, catalog, owners);
    }

    /// <summary>Replaces the database's owners.</summary>
    public void ChangeOwners(DatabaseOwners owners)
    {
        OwnerUsers = owners.Users;
        OwnerGroups = owners.Groups;
    }
}
