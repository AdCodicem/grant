using Grant.Inventory.Contracts;

namespace Grant.Inventory.Domain;

/// <summary>
/// The access profiles a database offers: at least one, each once, in their order. A request
/// names one of them (M02).
/// </summary>
public sealed record OfferedProfiles
{
    private OfferedProfiles(IReadOnlyList<AccessProfile> profiles) => Profiles = profiles;

    /// <summary>The profiles, distinct and in their order.</summary>
    public IReadOnlyList<AccessProfile> Profiles { get; }

    /// <summary>The profiles given, duplicates removed.</summary>
    /// <exception cref="ArgumentException">No profile, or a profile that does not exist.</exception>
    public static OfferedProfiles Create(IEnumerable<AccessProfile> profiles)
    {
        AccessProfile[] distinct = [.. profiles.Distinct().Order()];
        if (distinct.Length == 0)
        {
            throw new ArgumentException("A database offers at least one profile.", nameof(profiles));
        }

        foreach (var profile in distinct)
        {
            if (!Enum.IsDefined(profile))
            {
                throw new ArgumentException($"Unknown access profile {profile}.", nameof(profiles));
            }
        }

        return new OfferedProfiles(distinct);
    }

    /// <summary>Whether <paramref name="profile"/> is offered.</summary>
    public bool Offers(AccessProfile profile) => Profiles.Contains(profile);

    /// <inheritdoc />
    public bool Equals(OfferedProfiles? other) => other is not null && Profiles.SequenceEqual(other.Profiles);

    /// <inheritdoc />
    public override int GetHashCode() => Profiles.Aggregate(0, (hash, profile) => HashCode.Combine(hash, profile));
}
