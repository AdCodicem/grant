using Grant.Host.Auditing;
using Grant.SharedKernel.Auditing;

namespace Grant.Host.Authentication;

/// <summary>
/// Refuses a state-changing call that lacks the <c>X-CSRF: 1</c> header. A browser
/// sends a custom header cross-origin only after a CORS preflight, which this host
/// never allows; with the <c>SameSite=Strict</c> session cookie, a forged request
/// from another site cannot act on the user's behalf.
/// </summary>
internal sealed class CsrfHeaderFilter : IEndpointFilter
{
    public const string HeaderName = "X-CSRF";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method)
            || request.Headers[HeaderName] == "1")
        {
            return await next(context);
        }

        await HostAudit.RecordAsync(
            context.HttpContext,
            HostAudit.CallRefused,
            AuditOutcome.Refused,
            reason: "no anti-forgery header",
            details: HostAudit.CallOf(context.HttpContext, StatusCodes.Status400BadRequest));
        return TypedResults.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Missing anti-forgery header",
            detail: $"State-changing requests must carry the '{HeaderName}: 1' header.");
    }
}
