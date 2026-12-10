using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.Audit.Features.Chain;
using Grant.Audit.Features.Streams;
using Grant.Audit.Persistence;
using Grant.SharedKernel.Auditing;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.PurgeRecords;

/// <summary>
/// Deletes the oldest records past <see cref="AuditOptions.Retention"/>, oldest first, and keeps
/// the last one deleted as the chain's anchor, so the rest stays verifiable. It never deletes a
/// record that an enabled stream has not sent yet. The purge is recorded.
/// </summary>
public sealed record PurgeRecords : ICommand<PurgeResult>;

/// <summary>What a purge did.</summary>
/// <param name="Purged">How many records it deleted.</param>
/// <param name="AnchorSequence">The chain's anchor afterwards.</param>
public sealed record PurgeResult(long Purged, long AnchorSequence);

/// <summary>Handles <see cref="PurgeRecords"/>.</summary>
public sealed class PurgeRecordsHandler(
    AuditDbContext db,
    AuditChain chain,
    IOptions<AuditOptions> options,
    IOptions<AuditStreamOptions> streams,
    TimeProvider clock) : ICommandHandler<PurgeRecords, PurgeResult>
{
    /// <summary>The action a purge records.</summary>
    public const string Action = "audit.records.purged";

    /// <inheritdoc />
    public async ValueTask<PurgeResult> Handle(PurgeRecords command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var before = now - options.Value.Retention;
        // A record an enabled stream has not sent stays: the purge goes no further than the
        // slowest stream's cursor. Cursors only move forward, so reading them first is safe.
        var through = long.MaxValue;
        foreach (var stream in streams.Value.EnabledStreams)
        {
            through = Math.Min(through, await AuditStreamer.CursorAsync(db, stream, cancellationToken));
        }

        // The function deletes under the chain's lock, past the trigger that refuses any other delete.
        var purged = await db.Database
            .SqlQuery<long>($"SELECT audit.purge_before({before}, {through}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        var anchor = await db.Anchor.AsNoTracking().SingleAsync(cancellationToken);
        if (purged > 0)
        {
            await chain.AppendAsync(
                new AuditDraft(Guid.CreateVersion7(now), now, UserId.System, Action, AuditCategory.Change, AuditOutcome.Succeeded)
                {
                    Details = new JsonObject
                    {
                        ["purged"] = purged,
                        ["throughSequence"] = anchor.Sequence,
                        ["recordedBefore"] = AuditRecord.Format(before),
                    },
                },
                cancellationToken);
        }

        return new PurgeResult(purged, anchor.Sequence);
    }
}

/// <summary>Runs <see cref="PurgeRecords"/> every <see cref="AuditOptions.PurgeInterval"/>, unless switched off. Safe with several replicas.</summary>
internal sealed partial class AuditPurger(
    IServiceScopeFactory scopes,
    IOptions<AuditOptions> options,
    TimeProvider clock,
    ILogger<AuditPurger> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.PurgeEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.PurgeInterval, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new PurgeRecords(), stoppingToken);
                if (result.Purged > 0)
                {
                    LogPurged(result.Purged, result.AnchorSequence);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogPurgeFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Purged {Purged} audit records past retention; the chain now starts after record {AnchorSequence}.")]
    private partial void LogPurged(long purged, long anchorSequence);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The purge of the audit trail failed; the next run retries.")]
    private partial void LogPurgeFailed(Exception exception);
}
