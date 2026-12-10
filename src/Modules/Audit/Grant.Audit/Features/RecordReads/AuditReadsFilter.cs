using System.Text.Json.Nodes;
using Grant.Audit.Contracts;
using Grant.SharedKernel.Auditing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.RecordReads;

/// <summary>
/// Records every read of the API once it is answered and before its answer is sent: at the
/// <see cref="AuditLevel.Reads"/> level every <c>GET</c>, at every level the reads of the audit
/// trail itself. A read Grant cannot record is not served: the call answers <c>503</c>.
/// </summary>
public sealed partial class AuditReadsFilter(
    IAuditTrail trail,
    IOptionsMonitor<AuditOptions> options,
    TimeProvider clock,
    ILogger<AuditReadsFilter> logger) : IEndpointFilter
{
    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method))
        {
            return await next(context);
        }

        var module = ModuleOf(http.Request.Path);
        if (options.CurrentValue.Level != AuditLevel.Reads && module != "audit")
        {
            return await next(context);
        }

        var result = await next(context);
        var status = StatusOf(result);
        try
        {
            await trail.AppendAsync(Entry(http, module, status), http.RequestAborted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !http.RequestAborted.IsCancellationRequested)
        {
            LogReadNotRecorded(exception, http.Request.Path.Value);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "The audit trail is unavailable",
                detail: "Grant serves no read it cannot record; try again later.");
        }

        return result;
    }

    private AuditEntry Entry(HttpContext http, string module, int status)
    {
        var now = clock.GetUtcNow();
        var route = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var details = new JsonObject
        {
            ["method"] = http.Request.Method,
            ["route"] = route,
            ["path"] = http.Request.Path.Value,
            ["query"] = http.Request.QueryString.HasValue ? http.Request.QueryString.Value : null,
            ["status"] = status,
        };
        var subject = http.User.FindFirst("sub")?.Value;
        var actor = subject is not null && UserId.TryCreate(subject, out var user) ? user : UserId.Anonymous;
        return new AuditEntry(Guid.CreateVersion7(now), now, actor, $"{module}.api.read", AuditCategory.Read, OutcomeOf(status))
        {
            Targets = TargetsOf(http),
            Details = details,
            Source = HttpAuditSourceAccessor.Of(http),
        };
    }

    private static int StatusOf(object? result)
    {
        while (result is INestedHttpResult nested)
        {
            result = nested.Result;
        }

        return (result as IStatusCodeHttpResult)?.StatusCode ?? StatusCodes.Status200OK;
    }

    private static string ModuleOf(PathString path)
    {
        var segments = (path.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length > 1 ? segments[1].ToLowerInvariant() : "api";
    }

    private static List<AuditTarget> TargetsOf(HttpContext http)
    {
        var targets = new List<AuditTarget>();
        var route = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? string.Empty;
        if (http.Request.RouteValues.TryGetValue("id", out var id) && id is not null)
        {
            if (route.Contains("/databases/{id}", StringComparison.Ordinal))
            {
                targets.Add(new AuditTarget(AuditTarget.Database, id.ToString()!));
            }
            else if (route.Contains("/requests/{id}", StringComparison.Ordinal))
            {
                targets.Add(new AuditTarget(AuditTarget.Request, id.ToString()!));
            }
        }

        return targets;
    }

    private static AuditOutcome OutcomeOf(int status) => status switch
    {
        < 400 => AuditOutcome.Succeeded,
        StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden => AuditOutcome.Refused,
        _ => AuditOutcome.Failed,
    };

    [LoggerMessage(Level = LogLevel.Error, Message = "The read of {Path} could not be recorded in the audit trail; it answers 503.")]
    private partial void LogReadNotRecorded(Exception exception, string? path);
}
