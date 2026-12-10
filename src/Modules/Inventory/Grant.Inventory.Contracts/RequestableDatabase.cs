using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;

namespace Grant.Inventory.Contracts;

/// <summary>A database as the Access module needs it: its state, kind, owners and profiles.</summary>
/// <param name="Id">The database's identifier.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Engine">The engine that runs it.</param>
/// <param name="EnvironmentKind">The kind of its environment, which picks its default approval policy.</param>
/// <param name="OwnerUsers">The users who own it: they approve requests for it.</param>
/// <param name="OwnerGroups">The groups whose members own it.</param>
/// <param name="Profiles">The profiles it offers, in order.</param>
/// <param name="IsRetired">Whether it is retired: it accepts no new request and no decision.</param>
public sealed record RequestableDatabase(
    DatabaseId Id,
    string Name,
    DatabaseEngine Engine,
    EnvironmentKind EnvironmentKind,
    IReadOnlyList<UserId> OwnerUsers,
    IReadOnlyList<GroupName> OwnerGroups,
    IReadOnlyList<AccessProfile> Profiles,
    bool IsRetired)
{
    /// <summary>Whether access to it can be requested: governed, with an owner and a profile.</summary>
    public bool IsRequestable => !IsRetired && (OwnerUsers.Count > 0 || OwnerGroups.Count > 0) && Profiles.Count > 0;

    /// <summary>Whether <paramref name="user"/>, a member of <paramref name="groups"/>, owns the database.</summary>
    public bool IsOwnedBy(UserId user, IEnumerable<GroupName> groups)
        => OwnerUsers.Contains(user) || groups.Any(OwnerGroups.Contains);
}

/// <summary>Reads one database as Access needs it, retired or not; <see langword="null"/> when none has the identifier.</summary>
/// <param name="Id">The database's identifier.</param>
public sealed record GetRequestableDatabase(DatabaseId Id) : IQuery<RequestableDatabase?>;

/// <summary>Reads the databases among <paramref name="Ids"/> that exist, retired or not, in no particular order.</summary>
/// <param name="Ids">The databases' identifiers.</param>
public sealed record ListRequestableDatabases(IReadOnlyCollection<DatabaseId> Ids) : IQuery<IReadOnlyList<RequestableDatabase>>;

/// <summary>Lists the governed databases a user owns, directly or through one of their groups, by name.</summary>
/// <param name="User">The user.</param>
/// <param name="Groups">The user's groups, as their session gives them.</param>
public sealed record ListOwnedDatabases(UserId User, IReadOnlyCollection<GroupName> Groups) : IQuery<IReadOnlyList<RequestableDatabase>>;

/// <summary>Lists the governed databases of environments of <paramref name="Kind"/>, in no particular order.</summary>
/// <param name="Kind">The environment kind.</param>
public sealed record ListGovernedDatabasesOfKind(EnvironmentKind Kind) : IQuery<IReadOnlyList<RequestableDatabase>>;

/// <summary>Lists the governed databases of the environment named <paramref name="Environment"/>, in no particular order.</summary>
/// <param name="Environment">The environment's slug.</param>
public sealed record ListGovernedDatabasesInEnvironment(string Environment) : IQuery<IReadOnlyList<RequestableDatabase>>;
