using Grant.Access.Domain;
using Grant.Access.Features.Policies;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Grant.Access.Features.SubmitRequest;

/// <summary>The body of a request for access.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="Profile">The profile asked for, one the database offers.</param>
/// <param name="Duration">How long the access lasts, within the policy's longest duration.</param>
/// <param name="Reason">Why the requester asks.</param>
/// <param name="Start">When the access starts, up to 30 days ahead; <see langword="null"/> or absent for at approval.</param>
public sealed record SubmitRequestPayload(DatabaseId DatabaseId, AccessProfile Profile, AccessDuration Duration, RequestReason Reason, DateTimeOffset? Start = null);

/// <summary>Asks for access to a database, judged by the policy in force for it now.</summary>
/// <param name="Caller">Who asks.</param>
/// <param name="Request">What they ask for.</param>
public sealed record SubmitRequest(Caller Caller, SubmitRequestPayload Request) : ICommand<SubmitRequestOutcome>;

/// <summary>The request was submitted: pending, or approved at once by its policy.</summary>
/// <param name="Request">The request.</param>
public sealed record RequestSubmitted(RequestResponse Request);

/// <summary>A member of the request breaks a rule of the database or its policy.</summary>
/// <param name="Errors">The members and what is wrong with them.</param>
public sealed record RequestInvalid(IDictionary<string, string[]> Errors);

/// <summary>The database cannot be requested: no owner, or no one but the requester to approve.</summary>
/// <param name="Detail">Why.</param>
public sealed record DatabaseNotRequestable(string Detail);

/// <summary>The requester already has a pending, scheduled or active request on the database.</summary>
public sealed record RequestAlreadyOpen;

/// <summary>What submitting a request did.</summary>
public union SubmitRequestOutcome(RequestSubmitted, DatabaseNotFound, DatabaseRetired, DatabaseNotRequestable, RequestInvalid, RequestAlreadyOpen, RequestChangedConcurrently);

/// <summary>Handles <see cref="SubmitRequest"/>.</summary>
public sealed class SubmitRequestHandler(AccessDbContext db, ISender sender, TimeProvider clock, IOptions<AccessOptions> options)
    : ICommandHandler<SubmitRequest, SubmitRequestOutcome>
{
    /// <inheritdoc />
    public async ValueTask<SubmitRequestOutcome> Handle(SubmitRequest command, CancellationToken cancellationToken)
    {
        var (caller, asked) = (command.Caller, command.Request);
        if (await sender.Send(new GetRequestableDatabase(asked.DatabaseId), cancellationToken) is not { } database || !caller.Sees(database))
        {
            return new DatabaseNotFound();
        }

        if (database.IsRetired)
        {
            return new DatabaseRetired();
        }

        if (database.OwnerUsers.Count == 0 && database.OwnerGroups.Count == 0)
        {
            return new DatabaseNotRequestable("The database has no owner to approve requests.");
        }

        var (inForce, source) = await db.InForceAsync(database, cancellationToken);

        // No one is approved by a policy they may change: an owner or an administrator waits for another owner.
        var policy = caller.MayChangePolicyOf(database) ? inForce.WithoutAutoApproval() : inForce;
        var now = clock.GetUtcNow();
        if (Validate(asked, database, policy, now) is { Count: > 0 } errors)
        {
            return new RequestInvalid(errors);
        }

        if (!policy.ApprovesAlone(asked.Profile, asked.Duration) && !RequestRules.CanBeApproved(database, caller.Id, policy.Approvals))
        {
            return new DatabaseNotRequestable("No owner other than you can approve this request.");
        }

        // A lapse or an expiry not yet recorded would hold the index of open requests: record it first.
        var previous = await db.WithHistory()
            .Where(request => request.DatabaseId == database.Id && request.Requester == caller.Id
                && (request.Status == RequestStatus.Pending || (request.Status == RequestStatus.Approved && request.ClosedAs == null)))
            .ToListAsync(cancellationToken);
        foreach (var stale in previous)
        {
            stale.RecordLapse(now);
            stale.RecordExpiry(now);
        }

        if (previous.Any(request => request.IsOpenAt(now)))
        {
            return new RequestAlreadyOpen();
        }

        var submitted = AccessRequest.Submit(
            AccessRequestId.New(now),
            database.Id,
            caller.Id,
            asked.Profile,
            asked.Duration,
            asked.Reason,
            asked.Start,
            policy,
            source,
            now,
            options.Value.PendingRequestLifetime);
        db.Requests.Add(submitted);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AccessRequestConfiguration.OpenIndexName,
        })
        {
            return new RequestAlreadyOpen();
        }
        catch (DbUpdateException exception) when (RequestSaves.IsConcurrentChange(exception))
        {
            return new RequestChangedConcurrently();
        }

        return new RequestSubmitted(RequestResponse.From(submitted, database, caller, now, db.VersionOf(submitted)));
    }

    private static Dictionary<string, string[]> Validate(SubmitRequestPayload asked, RequestableDatabase database, ApprovalPolicy policy, DateTimeOffset now)
    {
        Dictionary<string, string[]> errors = [];
        if (!database.Profiles.Contains(asked.Profile))
        {
            errors["profile"] = ["The database does not offer this profile."];
        }

        if (asked.Duration > policy.MaxDuration)
        {
            errors["duration"] = [$"The database's policy allows at most {policy.MaxDuration}."];
        }

        if (asked.Start is { } start && !AccessRequest.IsValidStart(start, now))
        {
            errors["start"] = ["A start is ahead, at most 30 days."];
        }

        return errors;
    }
}

internal static class SubmitRequestEndpoint
{
    public static RouteHandlerBuilder MapSubmitRequest(this RouteGroupBuilder group)
        => group.MapPost("/requests", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("SubmitRequest")
            .WithSummary("Asks for access to a database: approved at once when its policy allows, pending otherwise.");

    private static async Task<Results<Created<RequestResponse>, NotFound, ValidationProblem, ProblemHttpResult>> HandleAsync(
        SubmitRequestPayload request,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(new SubmitRequest(Caller.From(user), request), cancellationToken) switch
        {
            RequestSubmitted submitted => TypedResults.Created($"/api/access/requests/{submitted.Request.Id}", submitted.Request),
            DatabaseNotFound => TypedResults.NotFound(),
            DatabaseRetired => AccessProblems.Retired(),
            DatabaseNotRequestable notRequestable => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Database not requestable",
                detail: notRequestable.Detail),
            RequestInvalid invalid => TypedResults.ValidationProblem(invalid.Errors),
            RequestAlreadyOpen => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Request already open",
                detail: "You have a pending, scheduled or active request on this database: cancel or relinquish it before asking again."),
            RequestChangedConcurrently => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Request changed concurrently",
                detail: "Your previous request on this database changed at the same time: retry."),
            null => throw new InvalidOperationException("Submitting a request returned no outcome."),
        };
}
