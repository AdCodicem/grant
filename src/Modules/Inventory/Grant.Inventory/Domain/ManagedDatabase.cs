using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;

namespace Grant.Inventory.Domain;

/// <summary>
/// A database whose access Grant governs. It is edited or retired, never deleted: a retired
/// database accepts no change and no new request, and its history stays for the audit trail.
/// Its engine never changes: another engine is another database.
/// </summary>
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
        SecretName? connectionSecret,
        DatabaseOwners owners,
        OfferedProfiles profiles)
    {
        if (!Enum.IsDefined(engine))
        {
            throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown database engine.");
        }

        return new ManagedDatabase(id, name, engine, environment, Validated(hosting), host, port, catalog, connectionSecret, owners, profiles);
    }

    /// <summary>Changes the database's attributes, all but its engine.</summary>
    /// <exception cref="InvalidOperationException">The database is retired.</exception>
    public void Edit(
        DatabaseName name,
        EnvironmentName environment,
        DatabaseHosting hosting,
        HostName host,
        PortNumber port,
        CatalogName catalog,
        SecretName? connectionSecret)
    {
        EnsureGoverned();
        Name = name;
        Environment = environment;
        Hosting = Validated(hosting);
        Host = host;
        Port = port;
        Catalog = catalog;
        ConnectionSecret = connectionSecret;
    }

    /// <summary>Replaces the database's owners.</summary>
    /// <exception cref="InvalidOperationException">The database is retired.</exception>
    public void ChangeOwners(DatabaseOwners owners)
    {
        EnsureGoverned();
        OwnerUsers = owners.Users;
        OwnerGroups = owners.Groups;
    }

    /// <summary>Replaces the access profiles the database offers.</summary>
    /// <exception cref="InvalidOperationException">The database is retired.</exception>
    public void ChangeProfiles(OfferedProfiles profiles)
    {
        EnsureGoverned();
        Profiles = profiles.Profiles;
    }

    /// <summary>Retires the database: it stays in the inventory, but nothing changes it any more.</summary>
    /// <exception cref="InvalidOperationException">The database is already retired.</exception>
    public void Retire(DateTimeOffset now)
    {
        EnsureGoverned();
        RetiredAt = now;
    }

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
