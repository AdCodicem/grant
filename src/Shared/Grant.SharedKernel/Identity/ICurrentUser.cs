using Grant.SharedKernel.Auditing;

namespace Grant.SharedKernel.Identity;

/// <summary>
/// The signed-in user of the current request, as their session says: their subject, their groups
/// (from the configured groups claim) and their roles. Owners are decided from it.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The user's OpenID Connect subject.</summary>
    UserId Id { get; }

    /// <summary>The user's groups, as the identity provider's groups claim names them.</summary>
    IReadOnlyList<GroupName> Groups { get; }

    /// <summary>Whether the user holds <paramref name="role"/>.</summary>
    bool IsInRole(string role);
}
