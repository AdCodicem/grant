using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;

namespace Grant.Inventory.Domain;

/// <summary>A database whose access Grant governs.</summary>
public sealed class ManagedDatabase : IAuditable
{
    private ManagedDatabase(
        DatabaseId id,
        DatabaseName name,
        DatabaseEngine engine,
        EnvironmentName environment,
        HostName host,
        PortNumber port,
        CatalogName catalog)
    {
        Id = id;
        Name = name;
        Engine = engine;
        Environment = environment;
        Host = host;
        Port = port;
        Catalog = catalog;
    }

    /// <summary>The database's identifier.</summary>
    public DatabaseId Id { get; private set; }

    /// <summary>The display name.</summary>
    public DatabaseName Name { get; private set; }

    /// <summary>The engine that runs the database.</summary>
    public DatabaseEngine Engine { get; private set; }

    /// <summary>The environment the database belongs to.</summary>
    public EnvironmentName Environment { get; private set; }

    /// <summary>The server's DNS name or IP address.</summary>
    public HostName Host { get; private set; }

    /// <summary>The server's port.</summary>
    public PortNumber Port { get; private set; }

    /// <summary>The database's name on its server.</summary>
    public CatalogName Catalog { get; private set; }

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
        HostName host,
        PortNumber port,
        CatalogName catalog)
    {
        if (!Enum.IsDefined(engine))
        {
            throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown database engine.");
        }

        return new ManagedDatabase(id, name, engine, environment, host, port, catalog);
    }
}
