using System.ComponentModel.DataAnnotations;

namespace Grant.Host.Authentication;

/// <summary>
/// The OpenID Connect provider users sign in with (section <c>Authentication:Oidc</c>).
/// Any provider works: Keycloak locally, Entra ID, Auth0, Okta or Zitadel in production.
/// The client secret comes from user secrets or the platform's secret store, never
/// from <c>appsettings.json</c>.
/// </summary>
internal sealed class OidcSettings
{
    public const string Section = "Authentication:Oidc";

    [Required]
    public string Authority { get; set; } = string.Empty;

    [Required]
    public string ClientId { get; set; } = string.Empty;

    public string? ClientSecret { get; set; }

    /// <summary>
    /// The claim that lists the user's groups, which may own databases: <c>groups</c> for
    /// Keycloak, Entra ID and Okta. The provider must put it in the ID token.
    /// </summary>
    [Required]
    public string GroupsClaim { get; set; } = "groups";

    /// <summary>Only a local provider over plain HTTP turns this off.</summary>
    public bool RequireHttpsMetadata { get; set; } = true;

    /// <summary>
    /// Scopes requested in addition to <c>openid</c>, <c>profile</c> and <c>email</c>: what the
    /// provider needs to issue a refresh token (<c>offline_access</c> for Entra ID), or the claims
    /// Grant reads.
    /// </summary>
    public IList<string> AdditionalScopes { get; } = [];
}
