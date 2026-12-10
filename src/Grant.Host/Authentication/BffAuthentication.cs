using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Grant.Host.Auditing;
using Grant.SharedKernel.Auditing;
using Microsoft.Extensions.Options;

namespace Grant.Host.Authentication;

/// <summary>Claim names as the provider issues them (no inbound claim mapping).</summary>
internal static class BffClaims
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Roles = "roles";
    public const string Email = "email";
    public const string IssuedAt = "iat";
}

/// <summary>
/// Backend for frontend: no script in the page can read a token. The host signs the user
/// in with OpenID Connect (authorization code with PKCE) and keeps the tokens encrypted in
/// a <c>__Host-</c> cookie (HttpOnly, Secure, SameSite=Strict) that only it can read. The
/// session follows the provider: <see cref="SessionCookieEvents"/> refreshes it with its
/// refresh token every few minutes and ends it after a fixed lifetime.
/// </summary>
internal static class BffAuthentication
{
    private const string CookieName = "__Host-grant";

    // The subject, the name and the email address Grant records; operators add more scopes.
    private static readonly string[] StandardScopes = ["openid", "profile", "email"];

    public static WebApplicationBuilder AddBffAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<OidcSettings>()
            .BindConfiguration(OidcSettings.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddOptions<SessionSettings>()
            .BindConfiguration(SessionSettings.Section)
            .Validate(settings => settings.IsValid, $"{SessionSettings.Section}: RefreshInterval and Lifetime are positive, the interval no longer than the lifetime.")
            .ValidateOnStart();
        builder.Services.AddSingleton<ProviderSessionRefresher>();
        builder.Services.AddScoped<SessionCookieEvents>();

        builder.Services
            .AddAuthentication(options =>
            {
                // API calls answer 401 instead of redirecting: the SPA calls /bff/login itself.
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            })
            .AddCookie(options =>
            {
                options.Cookie.Name = CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                // Idle sessions end after 8 hours; active ones after Authentication:Session:Lifetime.
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.EventsType = typeof(SessionCookieEvents);
            })
            .AddOpenIdConnect();

        builder.Services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
            .Configure<IOptions<OidcSettings>, TimeProvider>((options, settings, timeProvider) =>
            {
                var oidc = settings.Value;
                options.Authority = oidc.Authority;
                options.ClientId = oidc.ClientId;
                options.ClientSecret = oidc.ClientSecret;
                options.RequireHttpsMetadata = oidc.RequireHttpsMetadata;
                options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.ResponseType = "code";
                options.UsePkce = true;
                options.SaveTokens = true;
                options.MapInboundClaims = false;
                options.GetClaimsFromUserInfoEndpoint = true;
                // Kept, unlike the other protocol claims: the people directory orders sign-ins and
                // refreshes by when the provider issued their claims.
                options.ClaimActions.Remove(BffClaims.IssuedAt);
                options.Scope.Clear();
                foreach (var scope in StandardScopes.Union(oidc.AdditionalScopes, StringComparer.Ordinal))
                {
                    options.Scope.Add(scope);
                }

                options.TokenValidationParameters.NameClaimType = BffClaims.Name;
                options.TokenValidationParameters.RoleClaimType = BffClaims.Roles;
                // ID tokens expire by TimeProvider's clock, at sign-in and at each refresh alike.
                options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, parameters)
                    => IsWithinLifetime(notBefore, expires, parameters.ClockSkew, timeProvider.GetUtcNow());
                options.Events.OnRedirectToIdentityProviderForSignOut = AnswerSignOutLocation;
                options.Events.OnTokenValidated = RefuseReservedSubject;
                options.Events.OnRemoteFailure = RecordSignInFailure;
            });

        return builder;
    }

    /// <summary>Maps <c>/bff/login</c>, <c>/bff/logout</c> and <c>/bff/user</c>, the SPA's session endpoints.</summary>
    public static IEndpointRouteBuilder MapBffEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var bff = endpoints.MapGroup("/bff").WithTags("Session");

        bff.MapGet("/login", (string? returnUrl) => TypedResults.Challenge(
                new AuthenticationProperties { RedirectUri = LocalUrlOrRoot(returnUrl) },
                [OpenIdConnectDefaults.AuthenticationScheme]))
            .AllowAnonymous()
            .WithSummary("Signs the user in with the OpenID Connect provider, then returns to a local URL.");

        bff.MapPost("/logout", async (HttpContext context) =>
            {
                if (context.User.Identity?.IsAuthenticated == true)
                {
                    await HostAudit.RecordAsync(context, HostAudit.SignedOut, AuditOutcome.Succeeded);
                }

                return TypedResults.SignOut(
                    new AuthenticationProperties { RedirectUri = "/" },
                    [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]);
            })
            .AddEndpointFilter<CsrfHeaderFilter>()
            .WithSummary("Ends the session here; answers the provider's end-session URL, for the browser to go to.");

        bff.MapGet("/user", (HttpContext context, IOptions<OidcSettings> settings) => context.User.Identity?.IsAuthenticated == true
                ? Results.Ok(new SessionUser(
                    context.User.FindFirst(BffClaims.Subject)?.Value ?? string.Empty,
                    context.User.Identity.Name,
                    [.. context.User.FindAll(BffClaims.Roles).Select(claim => claim.Value)],
                    [.. context.User.FindAll(settings.Value.GroupsClaim).Select(claim => claim.Value)]))
                : Results.Unauthorized())
            .AllowAnonymous()
            .WithSummary("The signed-in user, or 401.");

        return endpoints;
    }

    // The SPA calls /bff/logout with fetch (it carries X-CSRF), and fetch cannot follow a
    // redirect to the provider's origin: answer the end-session URL instead, and the SPA
    // navigates to it. The session cookie is already deleted by then.
    private static Task AnswerSignOutLocation(RedirectContext context)
    {
        if (context.Request.Headers[CsrfHeaderFilter.HeaderName] != "1")
        {
            return Task.CompletedTask;
        }

        context.HandleResponse();
        context.Response.StatusCode = StatusCodes.Status200OK;
        return context.Response.WriteAsJsonAsync(new SignOutLocation(context.ProtocolMessage.CreateLogoutRequestUrl()));
    }

    // A subject only Grant uses would make a user and Grant one actor in the audit trail.
    private static Task RefuseReservedSubject(TokenValidatedContext context)
    {
        if (UserId.IsReserved(context.Principal?.FindFirst(BffClaims.Subject)?.Value))
        {
            context.Fail("The provider issued a subject reserved to Grant.");
        }

        return Task.CompletedTask;
    }

    private static async Task RecordSignInFailure(RemoteFailureContext context)
        => await HostAudit.RecordAsync(context.HttpContext, HostAudit.SignInFailed, AuditOutcome.Refused, reason: context.Failure?.Message);

    /// <summary>
    /// The lifetime check IdentityModel would make, against <paramref name="now"/>: an expiry is
    /// required, and the token is valid from its <c>nbf</c> to its <c>exp</c>, give or take the skew.
    /// </summary>
    internal static bool IsWithinLifetime(DateTime? notBefore, DateTime? expires, TimeSpan skew, DateTimeOffset now)
        => expires is { } expiresAt
            && new DateTimeOffset(expiresAt.ToUniversalTime()) >= now - skew
            && (notBefore is not { } notBeforeAt || new DateTimeOffset(notBeforeAt.ToUniversalTime()) <= now + skew)
            && (notBefore is null || notBefore <= expires);

    // Only a local path: an absolute URL here would make the login an open redirect.
    private static string LocalUrlOrRoot(string? returnUrl)
        => returnUrl is { Length: > 0 } && returnUrl[0] == '/' && !returnUrl.StartsWith("//", StringComparison.Ordinal)
            && !returnUrl.StartsWith("/\\", StringComparison.Ordinal)
            ? returnUrl
            : "/";
}

/// <summary>Where the browser goes to end the session at the provider.</summary>
/// <param name="Location">The provider's end-session URL.</param>
internal sealed record SignOutLocation(string Location);

/// <summary>The signed-in user, as the SPA sees it.</summary>
/// <param name="Subject">The OIDC subject.</param>
/// <param name="Name">The display name, when the provider gives one.</param>
/// <param name="Roles">The user's roles.</param>
/// <param name="Groups">The user's groups, from the configured groups claim.</param>
internal sealed record SessionUser(string Subject, string? Name, IReadOnlyList<string> Roles, IReadOnlyList<string> Groups);
