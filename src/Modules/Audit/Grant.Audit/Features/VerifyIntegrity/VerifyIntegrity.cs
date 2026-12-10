using Grant.Audit.Persistence;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Grant.Audit.Features.VerifyIntegrity;

/// <summary>Recomputes the hash chain from its anchor to its newest record.</summary>
public sealed record VerifyIntegrity : IQuery<IntegrityReport>;

/// <summary>What the check of the chain found.</summary>
/// <param name="Intact">Whether every record follows the previous one and carries its own hash.</param>
/// <param name="Checked">How many records were checked.</param>
/// <param name="AnchorSequence">The sequence number the chain starts after: 0, or the last record purged.</param>
/// <param name="AnchorHash">The hash it starts from: the genesis, or that record's.</param>
/// <param name="LastSequence">The newest record's sequence number; <see langword="null"/> when the chain is empty.</param>
/// <param name="FirstBrokenSequence">The first sequence number where the chain breaks: a record altered, removed or out of place.</param>
public sealed record IntegrityReport(bool Intact, long Checked, long AnchorSequence, string AnchorHash, long? LastSequence, long? FirstBrokenSequence);

/// <summary>Handles <see cref="VerifyIntegrity"/>.</summary>
public sealed class VerifyIntegrityHandler(AuditDbContext db) : IQueryHandler<VerifyIntegrity, IntegrityReport>
{
    /// <inheritdoc />
    public async ValueTask<IntegrityReport> Handle(VerifyIntegrity query, CancellationToken cancellationToken)
    {
        var anchor = await db.Anchor.AsNoTracking().SingleAsync(cancellationToken);
        var (expectedSequence, expectedPrevious) = (anchor.Sequence + 1, anchor.Hash);
        var (checkedCount, last) = (0L, (long?)null);
        await foreach (var record in db.Records.AsNoTracking().OrderBy(record => record.Sequence).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            checkedCount++;
            if (record.Sequence != expectedSequence || record.PreviousHash != expectedPrevious || record.Hash != record.ComputeHash())
            {
                // A record removed shows as the gap where the next one should be.
                return new IntegrityReport(false, checkedCount, anchor.Sequence, anchor.Hash, record.Sequence, Math.Min(record.Sequence, expectedSequence));
            }

            (expectedSequence, expectedPrevious, last) = (record.Sequence + 1, record.Hash, record.Sequence);
        }

        return new IntegrityReport(true, checkedCount, anchor.Sequence, anchor.Hash, last, null);
    }
}

/// <summary>Maps <c>GET /audit/integrity</c>.</summary>
public static class VerifyIntegrityEndpoint
{
    /// <summary>Maps the endpoint on <paramref name="group"/>.</summary>
    public static RouteHandlerBuilder MapVerifyIntegrity(this IEndpointRouteBuilder group)
        => group.MapGet("/integrity", HandleAsync)
            .WithName("VerifyAuditIntegrity")
            .WithSummary("Checks the audit trail's hash chain")
            .WithDescription("Recomputes every record's hash from the chain's anchor to its newest record, and answers whether the chain is intact and, if not, where it breaks.")
            .RequireAuthorization(AuditModule.ReadAllPolicy);

    private static async Task<Ok<IntegrityReport>> HandleAsync(ISender sender, CancellationToken cancellationToken)
        => TypedResults.Ok(await sender.Send(new VerifyIntegrity(), cancellationToken));
}
