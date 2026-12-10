using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.SharedKernel.Auditing;

/// <summary>The status code an endpoint's result answers, for the filters that record calls.</summary>
public static class HttpResultStatus
{
    /// <summary>
    /// The status <paramref name="result"/> answers: its own, through any <c>Results&lt;...&gt;</c>
    /// union; <c>403</c> for a forbid and <c>401</c> for a challenge, which the authentication
    /// handler answers; <c>200</c> for anything else.
    /// </summary>
    public static int Of(object? result)
    {
        while (result is INestedHttpResult nested)
        {
            result = nested.Result;
        }

        return result switch
        {
            IStatusCodeHttpResult { StatusCode: { } status } => status,
            ForbidHttpResult => StatusCodes.Status403Forbidden,
            ChallengeHttpResult => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status200OK,
        };
    }

    /// <summary>Whether <paramref name="status"/> refuses the call: <c>401</c> or <c>403</c>.</summary>
    public static bool IsRefusal(int status)
        => status is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden;
}
