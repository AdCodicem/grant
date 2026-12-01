using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;

namespace Grant.Inventory.Domain;

/// <summary>
/// The people who answer for a database: users (their OIDC subject) and groups of the identity
/// provider. They approve requests for it (M02); a database without an owner cannot be requested.
/// Each list holds distinct values, in ordinal order.
/// </summary>
public sealed record DatabaseOwners
{
    /// <summary>The most users, and the most groups, a database names as owners.</summary>
    public const int MaxPerKind = 50;

    private DatabaseOwners(IReadOnlyList<UserId> users, IReadOnlyList<GroupName> groups)
    {
        Users = users;
        Groups = groups;
    }

    /// <summary>No owner.</summary>
    public static DatabaseOwners None { get; } = new([], []);

    /// <summary>The users who own the database.</summary>
    public IReadOnlyList<UserId> Users { get; }

    /// <summary>The groups whose members own the database.</summary>
    public IReadOnlyList<GroupName> Groups { get; }

    /// <summary>Whether the database names no owner at all.</summary>
    public bool IsEmpty => Users.Count == 0 && Groups.Count == 0;

    /// <summary>The owners given, duplicates removed.</summary>
    /// <exception cref="ArgumentException">More than <see cref="MaxPerKind"/> users or groups.</exception>
    public static DatabaseOwners Create(IEnumerable<UserId> users, IEnumerable<GroupName> groups)
    {
        UserId[] distinctUsers = [.. users.Distinct().Order()];
        GroupName[] distinctGroups = [.. groups.Distinct().Order()];
        if (distinctUsers.Length > MaxPerKind)
        {
            throw new ArgumentException($"A database names at most {MaxPerKind} users as owners.", nameof(users));
        }

        if (distinctGroups.Length > MaxPerKind)
        {
            throw new ArgumentException($"A database names at most {MaxPerKind} groups as owners.", nameof(groups));
        }

        return new DatabaseOwners(distinctUsers, distinctGroups);
    }

    /// <inheritdoc />
    public bool Equals(DatabaseOwners? other)
        => other is not null && Users.SequenceEqual(other.Users) && Groups.SequenceEqual(other.Groups);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Users.Count, Groups.Count);
}
