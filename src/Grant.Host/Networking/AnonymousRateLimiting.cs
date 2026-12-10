using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Threading.RateLimiting;
using Grant.Host.Auditing;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Grant.Host.Networking;

/// <summary>
/// How many calls a client that is not signed in may make, per client address (section
/// <c>RateLimiting:Anonymous</c>): a fixed window of <see cref="PermitLimit"/> calls every
/// <see cref="Window"/>.
/// </summary>
internal sealed class AnonymousRateLimitSettings
{
    public const string Section = "RateLimiting:Anonymous";

    /// <summary>How many calls one client address may make in a window: 100 unless set.</summary>
    [Range(1, 1_000_000)]
    public int PermitLimit { get; set; } = 100;

    /// <summary>The window: a minute unless set.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// Limits the calls of clients that are not signed in, per client address (the connection's, or
/// the one a trusted proxy forwarded): the calls to <c>/api</c> and <c>/bff</c>, and the OpenID
/// Connect callbacks, which reach the provider and can record a failed sign-in. A call past the
/// limit answers <c>429</c> and is counted, not appended, in the audit trail. A signed-in user is
/// not limited. Built on ASP.NET Core's rate limiter, whose windows run on the system clock: the
/// limiter takes no <see cref="TimeProvider"/>.
/// </summary>
internal static class AnonymousRateLimiting
{
    private const string SignedInPartition = "signed-in";

    /// <summary>Registers the limiter and its settings, refusing to start on a value out of range.</summary>
    public static IServiceCollection AddAnonymousRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<AnonymousRateLimitSettings>()
            .BindConfiguration(AnonymousRateLimitSettings.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(Partition);
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                HostAudit.CountRefusal(context.HttpContext, StatusCodes.Status429TooManyRequests, HostAudit.TooManyCalls);
                return ValueTask.CompletedTask;
            };
        });
        return services;
    }

    /// <summary>
    /// Limits the OpenID Connect callbacks, which the authentication middleware answers itself:
    /// call it before <c>UseAuthentication</c>.
    /// </summary>
    public static IApplicationBuilder UseRateLimitedSignInCallbacks(this IApplicationBuilder app)
        => app.UseWhen(IsSignInCallback, branch => branch.UseRateLimiter());

    /// <summary>
    /// Limits the calls to <c>/api</c> and <c>/bff</c> of clients that are not signed in: call it
    /// after <c>UseAuthentication</c>, so that a signed-in user is known, and before
    /// <c>UseAuthorization</c>, so that a limited call is refused before it is recorded.
    /// </summary>
    public static IApplicationBuilder UseRateLimitedAnonymousCalls(this IApplicationBuilder app)
        => app.UseWhen(
            context => context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments("/bff", StringComparison.OrdinalIgnoreCase),
            branch => branch.UseRateLimiter());

    private static RateLimitPartition<string> Partition(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            return RateLimitPartition.GetNoLimiter(SignedInPartition);
        }

        var settings = context.RequestServices.GetRequiredService<IOptionsMonitor<AnonymousRateLimitSettings>>().CurrentValue;
        return RateLimitPartition.GetFixedWindowLimiter(
            $"anonymous {context.Connection.RemoteIpAddress}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.PermitLimit,
                Window = settings.Window,
                QueueLimit = 0,
            });
    }

    private static bool IsSignInCallback(HttpContext context)
    {
        var oidc = context.RequestServices.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);
        var path = context.Request.Path;
        return path == oidc.CallbackPath || path == oidc.SignedOutCallbackPath || path == oidc.RemoteSignOutPath;
    }
}
