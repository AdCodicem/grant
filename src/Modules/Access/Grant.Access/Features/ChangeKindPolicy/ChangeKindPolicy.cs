using Grant.Access.Domain;
using Grant.Access.Features.Policies;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Concurrency;
using Grant.SharedKernel.Serialization;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Grant.Access.Features.ChangeKindPolicy;

/// <summary>Replaces an environment kind's policy.</summary>
/// <param name="Kind">The environment kind.</param>
/// <param name="Policy">Its policy from now on.</param>
/// <param name="Version">The version the change was made from; none while the kind follows its default.</param>
public sealed record ChangeKindPolicy(EnvironmentKind Kind, ApprovalPolicy Policy, ResourceVersion? Version) : ICommand<ChangeKindPolicyOutcome>;

/// <summary>The policy was replaced.</summary>
/// <param name="Policy">The policy, as stored.</param>
public sealed record KindPolicyChanged(KindPolicyResponse Policy);

/// <summary>What changing a kind's policy did.</summary>
public union ChangeKindPolicyOutcome(KindPolicyChanged, VersionRequired, VersionStale);

/// <summary>Handles <see cref="ChangeKindPolicy"/>.</summary>
public sealed class ChangeKindPolicyHandler(AccessDbContext db, ICurrentActor actor, TimeProvider clock) : ICommandHandler<ChangeKindPolicy, ChangeKindPolicyOutcome>
{
    /// <inheritdoc />
    public async ValueTask<ChangeKindPolicyOutcome> Handle(ChangeKindPolicy command, CancellationToken cancellationToken)
    {
        if (await db.KindPolicies.FirstOrDefaultAsync(policy => policy.Kind == command.Kind, cancellationToken) is { } stored)
        {
            if (command.Version is not { } expected)
            {
                return new VersionRequired();
            }

            if (expected != db.VersionOf(stored))
            {
                return new VersionStale();
            }

            stored.Change(command.Policy, actor.Id, clock.GetUtcNow());
            return await db.TrySaveAsync(cancellationToken) ? new KindPolicyChanged(KindPolicyResponse.Stored(stored, db.VersionOf(stored))) : new VersionStale();
        }

        // A version names a stored policy the client read; there is none any more.
        if (command.Version is not null)
        {
            return new VersionStale();
        }

        var created = KindPolicy.Define(command.Kind, command.Policy, actor.Id, clock.GetUtcNow());
        db.KindPolicies.Add(created);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Defined concurrently, from the same default.
            return new VersionStale();
        }

        return new KindPolicyChanged(KindPolicyResponse.Stored(created, db.VersionOf(created)));
    }
}

internal static class ChangeKindPolicyEndpoint
{
    public static RouteHandlerBuilder MapChangeKindPolicy(this RouteGroupBuilder group)
        => group.MapPut("/policies/{kind}", HandleAsync)
            .RequireAuthorization(AccessModule.KindPoliciesWritePolicy)
            .WithName("ChangeKindPolicy")
            .WithSummary("Replaces an environment kind's approval policy.")
            .ProducesVersionProblems();

    private static async Task<Results<Ok<KindPolicyResponse>, NotFound, ValidationProblem, ProblemHttpResult>> HandleAsync(
        string kind,
        PolicyPayload request,
        [FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch,
        ISender sender,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (!WireNames.TryParse<EnvironmentKind>(kind, out var environmentKind))
        {
            return TypedResults.NotFound();
        }

        if (!request.TryToPolicy(out var policy, out var invalid))
        {
            return invalid;
        }

        return await sender.Send(new ChangeKindPolicy(environmentKind, policy, ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken) switch
        {
            KindPolicyChanged changed => Answer(response, changed.Policy),
            VersionRequired => ConditionalRequests.VersionRequiredProblem(),
            VersionStale => ConditionalRequests.VersionStaleProblem(),
            null => throw new InvalidOperationException("Changing a kind's policy returned no outcome."),
        };
    }

    private static Ok<KindPolicyResponse> Answer(HttpResponse response, KindPolicyResponse policy)
    {
        if (policy.Version is { } version)
        {
            response.SetETag(version);
        }

        return TypedResults.Ok(policy);
    }
}
