using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Microsoft.Extensions.Options;

namespace Grant.Host.Authentication;

/// <summary>
/// The signed-in user of the request, from the session's claims as the provider issued them
/// (<c>MapInboundClaims = false</c>): <c>sub</c>, the configured groups claim and <c>roles</c>.
/// A group the claim names with a control character is ignored: no owner can be named so.
/// </summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor, IOptions<OidcSettings> settings) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal User
        => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user
            ? user
            : throw new InvalidOperationException("No user is signed in to the current request.");

    public UserId Id => User.FindFirst(BffClaims.Subject)?.Value is { } subject
        ? UserId.Create(subject)
        : throw new InvalidOperationException("The session carries no subject.");

    public IReadOnlyList<GroupName> Groups
        => [.. User.FindAll(settings.Value.GroupsClaim)
            .Select(claim => GroupName.TryCreate(claim.Value, out var group) ? group : (GroupName?)null)
            .OfType<GroupName>()
            .Distinct()];

    public bool IsInRole(string role) => User.IsInRole(role);
}
