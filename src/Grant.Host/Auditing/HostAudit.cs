using System.Text.Json.Nodes;
using Grant.Audit.Contracts;
using Grant.Host.Authentication;
using Grant.SharedKernel.Auditing;

namespace Grant.Host.Auditing;

/// <summary>
/// The security events the host records itself, straight into the audit trail: they change no
/// module's state, so no outbox carries them. A record that cannot be written fails the call.
/// </summary>
internal static class HostAudit
{
    /// <summary>A sign-in that opened a session.</summary>
    public const string SignedIn = "security.session.signed-in";

    /// <summary>A sign-in the provider or Grant refused.</summary>
    public const string SignInFailed = "security.session.sign-in-failed";

    /// <summary>A sign-out.</summary>
    public const string SignedOut = "security.session.signed-out";

    /// <summary>A session Grant ended: its refresh refused, its lifetime reached, its subject reserved.</summary>
    public const string SessionEnded = "security.session.ended";

    /// <summary>A call refused: no session, no right, no anti-forgery header.</summary>
    public const string CallRefused = "security.call.refused";

    /// <summary>Records <paramref name="action"/> of the call in <paramref name="context"/>.</summary>
    public static ValueTask RecordAsync(
        HttpContext context,
        string action,
        AuditOutcome outcome,
        string? subject = null,
        string? reason = null,
        JsonObject? details = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var clock = context.RequestServices.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow();
        subject ??= context.User.FindFirst(BffClaims.Subject)?.Value;
        var actor = subject is not null && UserId.TryCreate(subject, out var user) ? user : UserId.Anonymous;
        var entry = new AuditEntry(Guid.CreateVersion7(now), now, actor, action, AuditCategory.Security, outcome)
        {
            Reason = reason,
            Details = details,
            Source = HttpAuditSourceAccessor.Of(context),
        };
        return context.RequestServices.GetRequiredService<IAuditTrail>().AppendAsync(entry, context.RequestAborted);
    }

    /// <summary>The method and path of a call, for a refused call's details.</summary>
    public static JsonObject CallOf(HttpContext context, int status) => new()
    {
        ["method"] = context.Request.Method,
        ["path"] = context.Request.Path.Value,
        ["status"] = status,
    };
}

/// <summary>
/// Records every call the authorization middleware refuses (401 without a session, 403 without the
/// right) before the default handler answers it.
/// </summary>
internal sealed class AuditingAuthorizationResultHandler : Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler
{
    private readonly Microsoft.AspNetCore.Authorization.Policy.AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        Microsoft.AspNetCore.Authorization.AuthorizationPolicy policy,
        Microsoft.AspNetCore.Authorization.Policy.PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            await HostAudit.RecordAsync(context, HostAudit.CallRefused, AuditOutcome.Refused, reason: "not signed in", details: HostAudit.CallOf(context, StatusCodes.Status401Unauthorized));
        }
        else if (authorizeResult.Forbidden)
        {
            await HostAudit.RecordAsync(context, HostAudit.CallRefused, AuditOutcome.Refused, reason: "not allowed", details: HostAudit.CallOf(context, StatusCodes.Status403Forbidden));
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
