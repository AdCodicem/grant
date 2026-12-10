using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;

namespace Grant.Inventory.Domain;

/// <summary>
/// A database whose access Grant governs. It is edited or retired, never deleted: a retired
/// database accepts no change and no new request, and its history stays for the audit trail.
/// Its engine never changes: another engine is another database.
/// </summary>
public sealed class ManagedDatabase : IAuditable, IPublishesEvents
{
    private readonly PendingEvents _events = new();

    private ManagedDatabase(
        DatabaseId id,
        DatabaseName name,
        DatabaseEngine engine,
        EnvironmentName environment,
        DatabaseHosting hosting,
        HostName host,
        PortNumber port,
        CatalogName catalog,
        SecretName? connectionSecret,
        DatabaseOwners owners,
        OfferedProfiles profiles)
    {
        Id = id;
        Name = name;
        Engine = engine;
        Environment = environment;
        Hosting = hosting;
        Host = host;
        Port = port;
        Catalog = catalog;
        ConnectionSecret = connectionSecret;
        OwnerUsers = owners.Users;
        OwnerGroups = owners.Groups;
        Profiles = profiles.Profiles;
    }

    // For EF Core: it sets the owners' and profiles' columns itself.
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

    /// <summary>
    /// The name of the secret that holds Grant's privileged credential for the server, never the
    /// credential itself; <see langword="null"/> until an administrator sets it.
    /// </summary>
    public SecretName? ConnectionSecret { get; private set; }

    /// <summary>The users who own the database, as stored.</summary>
    public IReadOnlyList<UserId> OwnerUsers { get; private set; } = [];

    /// <summary>The groups who own the database, as stored.</summary>
    public IReadOnlyList<GroupName> OwnerGroups { get; private set; } = [];

    /// <summary>The database's owners.</summary>
    public DatabaseOwners Owners => DatabaseOwners.Create(OwnerUsers, OwnerGroups);

    /// <summary>The access profiles the database offers, in their order.</summary>
    public IReadOnlyList<AccessProfile> Profiles { get; private set; } = [];

    /// <summary>The access profiles the database offers.</summary>
    public OfferedProfiles OfferedProfiles => OfferedProfiles.Create(Profiles);

    /// <summary>When the database was retired, or <see langword="null"/> while it is governed.</summary>
    public DateTimeOffset? RetiredAt { get; private set; }

    /// <summary>Whether the database is retired.</summary>
    public bool IsRetired => RetiredAt is not null;

    /// <inheritdoc />
    public UserId CreatedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public UserId ModifiedBy { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset ModifiedAt { get; private set; }

    /// <summary>Registers a database in <paramref name="environment"/>.</summary>
    public static ManagedDatabase Register(
        DatabaseId id,
        DatabaseName name,
        DatabaseEngine engine,
        DeploymentEnvironment environment,
        DatabaseHosting hosting,
        HostName host,
        PortNumber port,
        CatalogName catalog,
        SecretName? connectionSecret,
        DatabaseOwners owners,
        OfferedProfiles profiles,
        InventoryChange change)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(change);
        if (!Enum.IsDefined(engine))
        {
            throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown database engine.");
        }

        var database = new ManagedDatabase(id, name, engine, environment.Name, Validated(hosting), host, port, catalog, connectionSecret, owners, profiles);
        database._events.Raise(new DatabaseRegisteredEvent(
            id,
            name.Value,
            engine,
            environment.Name.Value,
            environment.Kind,
            database.Hosting,
            host,
            port,
            catalog.Value,
            connectionSecret,
            database.OwnerUsers,
            database.OwnerGroups,
            database.Profiles)
        {
            Id = change.NewEventId(),
            Actor = change.Actor,
            OccurredAt = change.At,
        });
        return database;
    }

    /// <summary>
    /// Changes the database's attributes, all but its engine, and moves it to
    /// <paramref name="environment"/> when it is another than <paramref name="currentEnvironment"/>.
    /// A change that changes nothing raises no event.
    /// </summary>
    /// <param name="name">The display name.</param>
    /// <param name="currentEnvironment">The environment the database belongs to now.</param>
    /// <param name="environment">The environment it belongs to from now on.</param>
    /// <param name="hosting">Who runs the server.</param>
    /// <param name="host">The server's DNS name or IP address.</param>
    /// <param name="port">The server's port.</param>
    /// <param name="catalog">The database's name on its server.</param>
    /// <param name="connectionSecret">The secret that holds Grant's credential, or <see langword="null"/>.</param>
    /// <param name="change">Who changes it, and when.</param>
    /// <exception cref="InvalidOperationException">The database is retired.</exception>
    /// <exception cref="ArgumentException"><paramref name="currentEnvironment"/> is not the database's environment.</exception>
    public void Edit(
        DatabaseName name,
        DeploymentEnvironment currentEnvironment,
        DeploymentEnvironment environment,
        DatabaseHosting hosting,
        HostName host,
        PortNumber port,
        CatalogName catalog,
        SecretName? connectionSecret,
        InventoryChange change)
    {
        ArgumentNullException.ThrowIfNull(currentEnvironment);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(change);
        EnsureGoverned();
        if (currentEnvironment.Name != Environment)
        {
            throw new ArgumentException($"The database {Id} belongs to {Environment}, not {currentEnvironment.Name}.", nameof(currentEnvironment));
        }

        hosting = Validated(hosting);
        var moved = environment.Name != Environment;
        var edited = new DatabaseEditedEvent
        {
            Id = change.NewEventId(),
            Actor = change.Actor,
            OccurredAt = change.At,
            DatabaseId = Id,
            Environment = environment.Name.Value,
            PreviousEnvironment = moved ? Environment.Value : null,
            Name = Changed(Name.Value, name.Value),
            Hosting = Changed(Hosting, hosting),
            Host = Changed(Host, host),
            Port = Changed(Port, port),
            Catalog = Changed(Catalog.Value, catalog.Value),
            ConnectionSecret = Changed(ConnectionSecret, connectionSecret),
        };
        if (!moved && edited is { Name: null, Hosting: null, Host: null, Port: null, Catalog: null, ConnectionSecret: null })
        {
            return;
        }

        Name = name;
        Environment = environment.Name;
        Hosting = hosting;
        Host = host;
        Port = port;
        Catalog = catalog;
        ConnectionSecret = connectionSecret;
        _events.Raise(edited);
        if (moved)
        {
            _events.Raise(new DatabaseMovedEvent(Id, currentEnvironment.Name.Value, currentEnvironment.Kind, environment.Name.Value, environment.Kind)
            {
                Id = change.NewEventId(),
                Actor = change.Actor,
                OccurredAt = change.At,
            });
        }
    }

    /// <summary>Replaces the database's owners; the owners it already has change nothing.</summary>
    /// <exception cref="InvalidOperationException">The database is retired.</exception>
    public void ChangeOwners(DatabaseOwners owners, InventoryChange change)
    {
        ArgumentNullException.ThrowIfNull(owners);
        ArgumentNullException.ThrowIfNull(change);
        EnsureGoverned();
        var previous = Owners;
        if (previous == owners)
        {
            return;
        }

        OwnerUsers = owners.Users;
        OwnerGroups = owners.Groups;
        _events.Raise(new DatabaseOwnersChangedEvent(Id, Environment.Value, previous.Users, previous.Groups, owners.Users, owners.Groups)
        {
            Id = change.NewEventId(),
            Actor = change.Actor,
            OccurredAt = change.At,
        });
    }

    /// <summary>Replaces the access profiles the database offers; the profiles it already offers change nothing.</summary>
    /// <exception cref="InvalidOperationException">The database is retired.</exception>
    public void ChangeProfiles(OfferedProfiles profiles, InventoryChange change)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(change);
        EnsureGoverned();
        var previous = OfferedProfiles;
        if (previous == profiles)
        {
            return;
        }

        Profiles = profiles.Profiles;
        _events.Raise(new DatabaseProfilesChangedEvent(Id, Environment.Value, previous.Profiles, profiles.Profiles)
        {
            Id = change.NewEventId(),
            Actor = change.Actor,
            OccurredAt = change.At,
        });
    }

    /// <summary>Retires the database: it stays in the inventory, but nothing changes it any more.</summary>
    /// <exception cref="InvalidOperationException">The database is already retired.</exception>
    public void Retire(InventoryChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        EnsureGoverned();
        RetiredAt = change.At;
        _events.Raise(new DatabaseRetiredEvent(Id, Name.Value, Environment.Value)
        {
            Id = change.NewEventId(),
            Actor = change.Actor,
            OccurredAt = change.At,
        });
    }

    /// <inheritdoc />
    public IReadOnlyList<IntegrationEvent> DequeueEvents() => _events.Dequeue();

    private static ValueChange<T>? Changed<T>(T previous, T current)
        => EqualityComparer<T>.Default.Equals(previous, current) ? null : new ValueChange<T>(previous, current);

    private void EnsureGoverned()
    {
        if (IsRetired)
        {
            throw new InvalidOperationException($"The database {Id} is retired: it accepts no change.");
        }
    }

    private static DatabaseHosting Validated(DatabaseHosting hosting)
        => Enum.IsDefined(hosting) ? hosting : throw new ArgumentOutOfRangeException(nameof(hosting), hosting, "Unknown database hosting.");
}
