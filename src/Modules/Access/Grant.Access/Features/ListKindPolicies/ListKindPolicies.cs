using Grant.Access.Features.Policies;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Concurrency;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Grant.Access.Features.ListKindPolicies;

/// <summary>Lists the environment kinds' policies: production first, then non-production.</summary>
public sealed record ListKindPolicies : IQuery<IReadOnlyList<KindPolicyResponse>>;

/// <summary>Handles <see cref="ListKindPolicies"/>.</summary>
public sealed class ListKindPoliciesHandler(AccessDbContext db) : IQueryHandler<ListKindPolicies, IReadOnlyList<KindPolicyResponse>>
{
    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<KindPolicyResponse>> Handle(ListKindPolicies query, CancellationToken cancellationToken)
    {
        var stored = await db.KindPolicies.ToListAsync(cancellationToken);
        return [.. Enum.GetValues<EnvironmentKind>().Select(kind => stored.FirstOrDefault(policy => policy.Kind == kind) is { } own
            ? KindPolicyResponse.Stored(own, db.VersionOf(own))
            : KindPolicyResponse.Default(kind))];
    }
}

internal static class ListKindPoliciesEndpoint
{
    public static RouteHandlerBuilder MapListKindPolicies(this RouteGroupBuilder group)
        => group.MapGet("/policies", HandleAsync)
            .RequireAuthorization(AccessModule.ReadPolicy)
            .WithName("ListKindPolicies")
            .WithSummary("Lists the environment kinds' approval policies.");

    private static async Task<Ok<IReadOnlyList<KindPolicyResponse>>> HandleAsync(ISender sender, CancellationToken cancellationToken)
        => TypedResults.Ok(await sender.Send(new ListKindPolicies(), cancellationToken));
}
