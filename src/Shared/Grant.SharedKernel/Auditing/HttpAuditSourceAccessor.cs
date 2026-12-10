using System.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace Grant.SharedKernel.Auditing;

/// <summary>The source of the current HTTP call: the client's address, its user agent and the trace.</summary>
public sealed class HttpAuditSourceAccessor(IHttpContextAccessor accessor) : IAuditSourceAccessor
{
    /// <summary>The longest user agent kept.</summary>
    public const int UserAgentMaxLength = 500;

    /// <inheritdoc />
    public AuditSource? Current => accessor.HttpContext is { } context ? Of(context) : null;

    /// <summary>The source of <paramref name="context"/>'s call.</summary>
    public static AuditSource Of(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var userAgent = context.Request.Headers.UserAgent.ToString();
        return new AuditSource(
            context.Connection.RemoteIpAddress?.ToString(),
            userAgent.Length == 0 ? null : userAgent[..Math.Min(userAgent.Length, UserAgentMaxLength)],
            Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier);
    }
}
