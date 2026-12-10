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

namespace Grant.Access.Features.RemoveDatabasePolicy;

/// <summary>Removes a database's own policy: it follows its environment kind's again.</summary>
/// <param name="DatabaseId">The database.</param>
/// <param name="Caller">Who removes it: an owner of the database or an inventory administrator.</param>
/// <param name="Version">The version of the policy the removal was made from.</param>
public sealed record RemoveDatabasePolicy(DatabaseId DatabaseId, Caller Caller, ResourceVersion? Version) : ICommand<RemoveDatabasePolicyOutcome>;

/// <summary>The database's own policy was removed.</summary>
/// <param name="Policy">The policy that decides its requests now, its kind's.</param>
public sealed record DatabasePolicyRemoved(DatabasePolicyResponse Policy);

/// <summary>The database has no policy of its own.</summary>
public sealed record NoOwnPolicy;

/// <summary>What removing a database's policy did.</summary>
public union RemoveDatabasePolicyOutcome(DatabasePolicyRemoved, DatabaseNotFound, NotAnOwner, DatabaseRetired, NoOwnPolicy, VersionRequired, VersionStale);

/// <summary>Handles <see cref="RemoveDatabasePolicy"/>.</summary>
public sealed class RemoveDatabasePolicyHandler(AccessDbContext db, ISender sender, TimeProvider clock) : ICommandHandler<RemoveDatabasePolicy, RemoveDatabasePolicyOutcome>
{
    /// <inheritdoc />
    public async ValueTask<RemoveDatabasePolicyOutcome> Handle(RemoveDatabasePolicy command, CancellationToken cancellationToken)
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

        if (await db.DatabasePolicies.FirstOrDefaultAsync(policy => policy.DatabaseId == database.Id, cancellationToken) is not { } own)
        {
            return new NoOwnPolicy();
        }

        if (command.Version is not { } expected)
        {
            return new VersionRequired();
        }

        if (expected != db.VersionOf(own))
        {
            return new VersionStale();
        }

        own.Remove(command.Caller.Id, clock.GetUtcNow());
        db.DatabasePolicies.Remove(own);
        return await db.TrySaveAsync(cancellationToken)
            ? new DatabasePolicyRemoved(await db.DescribeAsync(database, cancellationToken))
            : new VersionStale();
    }
}

internal static class RemoveDatabasePolicyEndpoint
{
    public static RouteHandlerBuilder MapRemoveDatabasePolicy(this RouteGroupBuilder group)
        => group.MapDelete("/databases/{id}/policy", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("RemoveDatabasePolicy")
            .WithSummary("Removes a database's own approval policy: it follows its environment kind's again.")
            .ProducesVersionProblems();

    private static async Task<Results<Ok<DatabasePolicyResponse>, NotFound, ProblemHttpResult>> HandleAsync(
        DatabaseId id,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ICurrentUser user,
        ISender sender,
        CancellationToken cancellationToken)
        => await sender.Send(new RemoveDatabasePolicy(id, Caller.From(user), ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken) switch
        {
            DatabasePolicyRemoved removed => TypedResults.Ok(removed.Policy),
            DatabaseNotFound => TypedResults.NotFound(),
            NotAnOwner => AccessProblems.NotAnOwner(),
            DatabaseRetired => AccessProblems.Retired(),
            NoOwnPolicy => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "No policy of its own",
                detail: "The database already follows its environment kind's policy."),
            VersionRequired => ConditionalRequests.VersionRequiredProblem(),
            VersionStale => ConditionalRequests.VersionStaleProblem(),
            null => throw new InvalidOperationException("Removing a database's policy returned no outcome."),
        };
}
