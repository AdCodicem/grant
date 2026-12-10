using System.Text.Json.Nodes;
using Grant.Audit.Contracts;
using Grant.Host.Authentication;
using Grant.SharedKernel.Auditing;
using Microsoft.AspNetCore.Diagnostics;

namespace Grant.Host.Auditing;

/// <summary>
/// The security events the host records itself, straight into the audit trail: they change no
/// module's state, so no outbox carries them. A record that cannot be written fails the call with
/// <see cref="SecurityEventNotRecordedException"/>, which answers <c>503</c>. Refusals anyone can
/// repeat at will (an anonymous <c>401</c>, a <c>429</c>) are counted instead, and written in
/// aggregate by the audit module.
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

    /// <summary>A call refused: no session, no right, no anti-forgery header, too many calls.</summary>
    public const string CallRefused = "security.call.refused";

    /// <summary>The reason of a call refused to a caller who is not signed in.</summary>
    public const string NotSignedIn = "not signed in";

    /// <summary>The reason of a call the rate limiter refused.</summary>
    public const string TooManyCalls = "too many calls";

    /// <summary>The key of <see cref="HttpContext.Items"/> that marks a call whose refusal is recorded.</summary>
    private static readonly object RefusalRecorded = new();

    /// <summary>Records <paramref name="action"/> of the call in <paramref name="context"/>.</summary>
    /// <exception cref="SecurityEventNotRecordedException">The record could not be written.</exception>
    public static async ValueTask RecordAsync(
        HttpContext context,
        string action,
        AuditOutcome outcome,
        string? subject = null,
        string? reason = null,
        JsonObject? details = null)
    {
        var entry = EntryOf(context, action, outcome, subject, reason, details);
        try
        {
            await context.RequestServices.GetRequiredService<IAuditTrail>().AppendAsync(entry, context.RequestAborted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !context.RequestAborted.IsCancellationRequested)
        {
            throw new SecurityEventNotRecordedException(action, exception);
        }
    }

    /// <summary>
    /// Records the call in <paramref name="context"/> as refused with <paramref name="status"/>
    /// (<c>401</c> or <c>403</c>), once: a call whose refusal is already recorded is not recorded again.
    /// A <c>401</c> to a caller who is not signed in is counted (<see cref="CountRefusal"/>), not
    /// appended: anyone can repeat it at will.
    /// </summary>
    public static async ValueTask RecordRefusalAsync(HttpContext context, int status)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Items.TryAdd(RefusalRecorded, true))
        {
            return;
        }

        if (status == StatusCodes.Status401Unauthorized && context.User.Identity?.IsAuthenticated != true)
        {
            CountRefusal(context, status, NotSignedIn);
            return;
        }

        var reason = status == StatusCodes.Status401Unauthorized ? NotSignedIn : "not allowed";
        await RecordAsync(context, CallRefused, AuditOutcome.Refused, reason: reason, details: CallOf(context, status));
    }

    /// <summary>
    /// Counts the call in <paramref name="context"/> as refused with <paramref name="status"/>: the
    /// audit trail receives one <see cref="CallRefused"/> per client address, reason and interval,
    /// carrying the number of calls, whatever their number. Touches no database.
    /// </summary>
    public static void CountRefusal(HttpContext context, int status, string reason)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.RequestServices.GetRequiredService<IAuditCounter>()
            .Count(EntryOf(context, CallRefused, AuditOutcome.Refused, subject: null, reason, CallOf(context, status)));
    }

    private static AuditEntry EntryOf(HttpContext context, string action, AuditOutcome outcome, string? subject, string? reason, JsonObject? details)
    {
        ArgumentNullException.ThrowIfNull(context);
        var clock = context.RequestServices.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow();
        subject ??= context.User.FindFirst(BffClaims.Subject)?.Value;
        var actor = subject is not null && UserId.TryCreate(subject, out var user) ? user : UserId.Anonymous;
        return new AuditEntry(Guid.CreateVersion7(now), now, actor, action, AuditCategory.Security, outcome)
        {
            Reason = reason,
            Details = details,
            Source = HttpAuditSourceAccessor.Of(context),
        };
    }

    /// <summary>The method, route and path of a call, for a refused call's details.</summary>
    public static JsonObject CallOf(HttpContext context, int status) => new()
    {
        ["method"] = context.Request.Method,
        ["route"] = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText,
        ["path"] = context.Request.Path.Value,
        ["status"] = status,
    };
}

/// <summary>
/// Records every call the authorization middleware refuses (401 without a session, 403 without the
/// right) before the default handler answers it. The endpoint never runs, so
/// <see cref="RefusedCallFilter"/> never sees these calls.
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
            await HostAudit.RecordRefusalAsync(context, StatusCodes.Status401Unauthorized);
        }
        else if (authorizeResult.Forbidden)
        {
            await HostAudit.RecordRefusalAsync(context, StatusCodes.Status403Forbidden);
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}

/// <summary>
/// Records every <c>401</c> and <c>403</c> an <c>/api</c> endpoint answers itself (a resource
/// check in a handler: deciding one's own request, changing the policy of a database one does not
/// own, a <c>Forbid()</c>) as <see cref="HostAudit.CallRefused"/>, before the answer is sent. The
/// authorization middleware's refusals never reach an endpoint filter: they are recorded by
/// <see cref="AuditingAuthorizationResultHandler"/>. A refused read is recorded here only, not as
/// a read.
/// </summary>
internal sealed class RefusedCallFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var result = await next(context);
        var status = HttpResultStatus.Of(result);
        if (HttpResultStatus.IsRefusal(status))
        {
            await HostAudit.RecordRefusalAsync(context.HttpContext, status);
        }

        return result;
    }
}

/// <summary>A security event the audit trail could not record: the call is not served.</summary>
internal sealed class SecurityEventNotRecordedException(string action, Exception innerException)
    : Exception($"The security event '{action}' could not be recorded in the audit trail.", innerException)
{
    /// <summary>The action that was not recorded.</summary>
    public string Action { get; } = action;
}

/// <summary>
/// Answers <c>503</c> for a call whose security event could not be recorded, as the reads filter
/// does for a read: an action Grant cannot record is not served, and that is no server error.
/// </summary>
internal sealed class SecurityEventNotRecordedHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not SecurityEventNotRecordedException)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "The audit trail is unavailable",
                Detail = "Grant serves no call it cannot record; try again later.",
            },
        });
        return true;
    }
}
