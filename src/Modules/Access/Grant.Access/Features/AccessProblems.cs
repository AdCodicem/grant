using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.Access.Features;

/// <summary>The problem details the Access module's endpoints share.</summary>
internal static class AccessProblems
{
    public static ProblemHttpResult NotAnOwner()
        => TypedResults.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Not an owner",
            detail: "Only the database's owners and inventory administrators do this.");

    public static ProblemHttpResult Retired()
        => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Database retired",
            detail: "A retired database accepts no new request and no change of policy.");
}
