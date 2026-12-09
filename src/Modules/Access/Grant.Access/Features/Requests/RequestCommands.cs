using Grant.Access.Domain;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.Access.Features.Requests;

/// <summary>The request after the change.</summary>
/// <param name="Request">The request, as the caller sees it now.</param>
public sealed record RequestChanged(RequestResponse Request);

/// <summary>No request with that identifier, or not one the caller sees.</summary>
public sealed record RequestNotFound;

/// <summary>The caller may not do that to the request.</summary>
/// <param name="Detail">Why.</param>
public sealed record ActionNotAllowed(string Detail);

/// <summary>The request is not in a state that allows it.</summary>
/// <param name="Title">The problem.</param>
/// <param name="Detail">What the client can do.</param>
public sealed record RequestStateConflict(string Title, string Detail);

/// <summary>Someone else changed the request at the same time.</summary>
public sealed record RequestChangedConcurrently;

/// <summary>What a change of a request's state did.</summary>
public union RequestChangeOutcome(RequestChanged, RequestNotFound, ActionNotAllowed, RequestStateConflict, RequestChangedConcurrently);

/// <summary>Loads a request, checks the caller's right and the request's state, applies a change and saves it.</summary>
internal static class RequestCommands
{
    public static readonly RequestStateConflict NotPending = new(
        "Request not pending",
        "The request was already decided, cancelled or lapsed.");

    public static readonly RequestStateConflict NoOpenGrant = new(
        "No open grant",
        "The request's grant is not scheduled or active: it was never granted, or it ended.");

    public static readonly RequestStateConflict Retired = new(
        "Database retired",
        "The database is retired: its requests are no longer decided.");

    /// <summary>
    /// Applies <paramref name="change"/> once <paramref name="check"/> allows it; <paramref name="check"/>
    /// answers <see langword="null"/> to allow, or the outcome to give instead.
    /// </summary>
    public static async ValueTask<RequestChangeOutcome> ChangeAsync(
        AccessDbContext db,
        ISender sender,
        TimeProvider clock,
        AccessRequestId id,
        Caller caller,
        Func<AccessRequest, RequestableDatabase, DateTimeOffset, RequestChangeOutcome?> check,
        Action<AccessRequest, DateTimeOffset> change,
        CancellationToken cancellationToken)
    {
        if (await db.FindRequestAsync(id, cancellationToken) is not { } request
            || await sender.Send(new GetRequestableDatabase(request.DatabaseId), cancellationToken) is not { } database
            || !caller.Sees(request, database))
        {
            return new RequestNotFound();
        }

        var now = clock.GetUtcNow();
        if (check(request, database, now) is { } refused)
        {
            return refused;
        }

        change(request, now);
        return await db.TrySaveRequestAsync(cancellationToken)
            ? new RequestChanged(RequestResponse.From(request, database, caller, now, db.VersionOf(request)))
            : new RequestChangedConcurrently();
    }

    public static Results<Ok<RequestResponse>, NotFound, ProblemHttpResult> ToResult(RequestChangeOutcome outcome) => outcome switch
    {
        RequestChanged changed => TypedResults.Ok(changed.Request),
        RequestNotFound => TypedResults.NotFound(),
        ActionNotAllowed notAllowed => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Not allowed", detail: notAllowed.Detail),
        RequestStateConflict conflict => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: conflict.Title, detail: conflict.Detail),
        RequestChangedConcurrently => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Request changed concurrently",
            detail: "Someone changed the request at the same time: read it again, then retry."),
        null => throw new InvalidOperationException("Changing a request returned no outcome."),
    };
}
