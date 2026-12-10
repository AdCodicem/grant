using Grant.Access.Domain;
using Grant.Access.Features.Policies;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Access.Features.ChangeDatabasePolicy;

/// <summary>Gives a database its own policy, or replaces it.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="Caller">Who changes it: an owner of the database or an inventory administrator.</param>
/// <param name="Policy">The database's policy from now on.</param>
/// <param name="Version">The version of its own policy the change was made from; none while it follows its kind.</param>
public sealed record ChangeDatabasePolicy(DatabaseId DatabaseId, Caller Caller, ApprovalPolicy Policy, ResourceVersion? Version)
    : ICommand<ChangeDatabasePolicyOutcome>;

/// <summary>The database's own policy was stored.</summary>
/// <param name="Policy">The policy, as stored.</param>
public sealed record DatabasePolicyChanged(DatabasePolicyResponse Policy);

/// <summary>What changing a database's policy did.</summary>
public union ChangeDatabasePolicyOutcome(DatabasePolicyChanged, DatabaseNotFound, NotAnOwner, DatabaseRetired, VersionRequired, VersionStale);

/// <summary>Handles <see cref="ChangeDatabasePolicy"/>.</summary>
public sealed class ChangeDatabasePolicyHandler(AccessDbContext db, ISender sender, TimeProvider clock) : ICommandHandler<ChangeDatabasePolicy, ChangeDatabasePolicyOutcome>
{
    /// <inheritdoc />
    public async ValueTask<ChangeDatabasePolicyOutcome> Handle(ChangeDatabasePolicy command, CancellationToken cancellationToken)
    {
        if (await sender.Send(new GetRequestableDatabase(command.DatabaseId), cancellationToken) is not { } database
            || !command.Caller.Sees(database))
        {
            return new DatabaseNotFound();
        }

        if (!command.Caller.MayChangePolicyOf(database))
        {
            return new NotAnOwner();
        }

        if (database.IsRetired)
        {
            return new DatabaseRetired();
        }

        if (await db.DatabasePolicies.FirstOrDefaultAsync(policy => policy.DatabaseId == database.Id, cancellationToken) is { } own)
        {
            if (command.Version is not { } expected)
            {
                return new VersionRequired();
            }

            if (expected != db.VersionOf(own))
            {
                return new VersionStale();
            }

            own.Change(command.Policy, command.Caller.Id, clock.GetUtcNow());
            return await db.TrySaveAsync(cancellationToken)
                ? new DatabasePolicyChanged(await db.DescribeAsync(database, cancellationToken))
                : new VersionStale();
        }

        // A version names an own policy the client read; there is none any more.
        if (command.Version is not null)
        {
            return new VersionStale();
        }

        db.DatabasePolicies.Add(DatabasePolicy.Define(database.Id, command.Policy, command.Caller.Id, clock.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Defined concurrently, from the kind's policy.
            return new VersionStale();
        }

        return new DatabasePolicyChanged(await db.DescribeAsync(database, cancellationToken));
    }
}

internal static class ChangeDatabasePolicyEndpoint
{
    public static RouteHandlerBuilder MapChangeDatabasePolicy(this RouteGroupBuilder group)
        => group.MapPut("/databases/{id}/policy", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("ChangeDatabasePolicy")
            .WithSummary("Gives a database its own approval policy, or replaces it; its owners and inventory administrators only.")
            .ProducesVersionProblems();

    private static async Task<Results<Ok<DatabasePolicyResponse>, NotFound, ValidationProblem, ProblemHttpResult>> HandleAsync(
        DatabaseId id,
        PolicyPayload request,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ICurrentUser user,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (!request.TryToPolicy(out var policy, out var invalid))
        {
            return invalid;
        }

        return await sender.Send(new ChangeDatabasePolicy(id, Caller.From(user), policy, ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken) switch
        {
            DatabasePolicyChanged changed => Answer(response, changed.Policy),
            DatabaseNotFound => TypedResults.NotFound(),
            NotAnOwner => AccessProblems.NotAnOwner(),
            DatabaseRetired => AccessProblems.Retired(),
            VersionRequired => ConditionalRequests.VersionRequiredProblem(),
            VersionStale => ConditionalRequests.VersionStaleProblem(),
            null => throw new InvalidOperationException("Changing a database's policy returned no outcome."),
        };
    }

    private static Ok<DatabasePolicyResponse> Answer(HttpResponse response, DatabasePolicyResponse policy)
    {
        if (policy.Version is { } version)
        {
            response.SetETag(version);
        }

        return TypedResults.Ok(policy);
    }
}
