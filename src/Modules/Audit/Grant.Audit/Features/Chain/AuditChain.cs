using Grant.Audit.Contracts;
using Grant.Audit.Domain;
using Grant.Audit.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Grant.Audit.Features.Chain;

/// <summary>
/// Appends records at the end of the chain, one at a time: under the chain's advisory lock, it
/// reads the last record (or the anchor), links the new one to its hash and saves it, so the
/// sequence has no gap and the chain no fork, whatever the number of replicas. An append waits
/// for the lock <see cref="LockTimeout"/> at most, then fails: a burst of appends cannot hold
/// pooled connections indefinitely.
/// </summary>
public sealed class AuditChain(AuditDbContext db, TimeProvider clock)
{
    /// <summary>How long an append waits for the chain's lock before it fails, as PostgreSQL's <c>lock_timeout</c>.</summary>
    public const string LockTimeout = "15s";

    /// <summary>
    /// Appends <paramref name="draft"/>; answers <see langword="false"/> when its action was already
    /// recorded, which delivery at least once allows.
    /// </summary>
    public async Task<bool> AppendAsync(AuditDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // For this transaction only: the pooled connection goes back with its default.
        await db.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', {LockTimeout}, true)", cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AuditChainLock.Key})", cancellationToken);
        if (await db.Records.AnyAsync(record => record.EventId == draft.EventId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var last = await db.Records.AsNoTracking()
            .OrderByDescending(record => record.Sequence)
            .Select(record => new ChainEnd(record.Sequence, record.Hash))
            .FirstOrDefaultAsync(cancellationToken)
            ?? await db.Anchor.AsNoTracking().Select(anchor => new ChainEnd(anchor.Sequence, anchor.Hash)).SingleAsync(cancellationToken);
        db.Records.Add(AuditRecord.Append(draft, last.Sequence + 1, last.Hash, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
        return true;
    }

    private sealed record ChainEnd(long Sequence, string Hash);
}

/// <summary>Appends the host's direct entries: reads, sign-outs, refused calls.</summary>
internal sealed class DirectAuditTrail(AuditChain chain) : IAuditTrail
{
    public async ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await chain.AppendAsync(
            new AuditDraft(entry.Id, entry.OccurredAt, entry.Actor, entry.Action, entry.Category, entry.Outcome)
            {
                Targets = entry.Targets,
                Reason = entry.Reason,
                Details = entry.Details,
                ClientAddress = entry.Source?.ClientAddress,
                UserAgent = entry.Source?.UserAgent,
                TraceId = entry.Source?.TraceId,
            },
            cancellationToken);
    }
}
