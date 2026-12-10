using System.Globalization;
using System.Security.Claims;
using Grant.Host.Auditing;
using Grant.Identity.Contracts;
using Grant.Identity.Features.RecordPerson;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Grant.Host.Authentication;

/// <summary>
/// The session cookie's life: stamped and recorded in the people directory at sign-in; at each
/// request, ended once it is <see cref="SessionSettings.Lifetime"/> old, however active; refreshed
/// at the provider every <see cref="SessionSettings.RefreshInterval"/>, which replaces its roles
/// and groups and records the person again; ended when that refresh fails (fail closed). API calls
/// answer 401 or 403 instead of redirecting.
/// </summary>
internal sealed partial class SessionCookieEvents(
    ProviderSessionRefresher refresher,
    ISender sender,
    TimeProvider timeProvider,
    IOptions<SessionSettings> sessionSettings,
    IOptions<OidcSettings> oidcSettings,
    ILogger<SessionCookieEvents> logger) : CookieAuthenticationEvents
{
    // Kept in the cookie's properties: the cookie's own IssuedUtc moves at each renewal.
    private const string StartedAtItem = ".grant.session.started";
    private const string RefreshedAtItem = ".grant.session.refreshed";

    public override async Task SigningIn(CookieSigningInContext context)
    {
        var now = timeProvider.GetUtcNow();
        context.Properties.Items[StartedAtItem] = Format(now);
        context.Properties.Items[RefreshedAtItem] = Format(now);
        if (context.Principal is { } principal)
        {
            await RecordPersonAsync(principal, context.HttpContext.RequestAborted);
            await HostAudit.RecordAsync(context.HttpContext, HostAudit.SignedIn, AuditOutcome.Succeeded, principal.FindFirst(BffClaims.Subject)?.Value);
        }
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var settings = sessionSettings.Value;
        var now = timeProvider.GetUtcNow();
        if (UserId.IsReserved(context.Principal?.FindFirst(BffClaims.Subject)?.Value))
        {
            await EndAsync(context, "its subject is reserved to Grant");
            return;
        }

        if (context.Principal is not { } principal
            || !TryRead(context.Properties, StartedAtItem, out var startedAt)
            || !TryRead(context.Properties, RefreshedAtItem, out var refreshedAt))
        {
            await EndAsync(context, "it carries no start time");
            return;
        }

        if (now - startedAt >= settings.Lifetime)
        {
            await EndAsync(context, "it reached its lifetime");
            return;
        }

        if (now - refreshedAt < settings.RefreshInterval)
        {
            return;
        }

        var outcome = await refresher.RefreshAsync(principal, context.Properties, context.HttpContext.RequestAborted);
        switch (outcome)
        {
            case SessionRefreshed refreshed:
                context.Properties.Items[RefreshedAtItem] = Format(now);
                context.ReplacePrincipal(refreshed.Principal);
                context.ShouldRenew = true;
                await RecordPersonAsync(refreshed.Principal, context.HttpContext.RequestAborted);
                break;
            case SessionRefreshRefused refused:
                await EndAsync(context, refused.Reason);
                break;
            case null:
                throw new InvalidOperationException("Refreshing a session returned no outcome.");
        }
    }

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        // API calls answer 401 instead of redirecting: the SPA calls /bff/login itself.
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    private async Task EndAsync(CookieValidatePrincipalContext context, string reason)
    {
        var subject = context.Principal?.FindFirst(BffClaims.Subject)?.Value;
        LogSessionEnded(subject, reason);
        await HostAudit.RecordAsync(context.HttpContext, HostAudit.SessionEnded, AuditOutcome.Refused, UserId.IsReserved(subject) ? null : subject, reason);
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
    }

    // The provider's claims, as far as they are valid: a malformed name, email or group is left
    // out rather than refusing the sign-in; the subject is required. They are ordered by the ID
    // token's iat, which OpenID Connect requires; without one, by when the host handled them.
    private async Task RecordPersonAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var subject = UserId.Create(principal.FindFirst(BffClaims.Subject)?.Value
            ?? throw new InvalidOperationException("The provider's tokens carry no subject."));
        PersonName? name = principal.FindFirst(BffClaims.Name)?.Value is { } nameClaim && PersonName.TryCreate(nameClaim, out var validName)
            ? validName
            : null;
        EmailAddress? email = principal.FindFirst(BffClaims.Email)?.Value is { } emailClaim && EmailAddress.TryCreate(emailClaim, out var validEmail)
            ? validEmail
            : null;
        GroupName[] groups =
        [
            .. principal.FindAll(oidcSettings.Value.GroupsClaim)
                .Select(claim => GroupName.TryCreate(claim.Value, out var group) ? group : (GroupName?)null)
                .OfType<GroupName>(),
        ];
        var issuedAt = ReadIssuedAt(principal) ?? timeProvider.GetUtcNow();
        await sender.Send(new RecordPerson(subject, name, email, groups, issuedAt), cancellationToken);
    }

    // NumericDate (RFC 7519): seconds since the epoch, in the range DateTimeOffset holds.
    private static DateTimeOffset? ReadIssuedAt(ClaimsPrincipal principal)
        => principal.FindFirst(BffClaims.IssuedAt)?.Value is { } value
            && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : null;

    private static string Format(DateTimeOffset instant) => instant.ToString("o", CultureInfo.InvariantCulture);

    private static bool TryRead(AuthenticationProperties properties, string item, out DateTimeOffset instant)
    {
        instant = default;
        return properties.Items.TryGetValue(item, out var value)
            && DateTimeOffset.TryParseExact(value, "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out instant);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The session of {Subject} ended: {Reason}")]
    private partial void LogSessionEnded(string? subject, string reason);
}
