using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;

namespace Grant.Host.Authentication;

/// <summary>Claim names as the provider issues them (no inbound claim mapping).</summary>
internal static class BffClaims
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Roles = "roles";
}

/// <summary>
/// Backend for frontend: no script in the page can read a token. The host signs the user
/// in with OpenID Connect (authorization code with PKCE) and keeps the tokens encrypted in
/// a <c>__Host-</c> cookie (HttpOnly, Secure, SameSite=Strict) that only it can read.
/// </summary>
internal static class BffAuthentication
{
    private const string CookieName = "__Host-grant";

    public static WebApplicationBuilder AddBffAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<OidcSettings>()
            .BindConfiguration(OidcSettings.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();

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
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            })
            .AddOpenIdConnect();

        builder.Services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
            .Configure<IOptions<OidcSettings>>((options, settings) =>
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
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("profile");
                options.TokenValidationParameters.NameClaimType = BffClaims.Name;
                options.TokenValidationParameters.RoleClaimType = BffClaims.Roles;
                options.Events.OnRedirectToIdentityProviderForSignOut = AnswerSignOutLocation;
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

        bff.MapPost("/logout", () => TypedResults.SignOut(
                new AuthenticationProperties { RedirectUri = "/" },
                [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]))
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
