using System.Security.Cryptography;
using System.Text;
using Grant.Audit.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.Streams;

/// <summary>What one run of a stream did.</summary>
/// <param name="Sent">Records the receiver took; the cursor moved past them.</param>
/// <param name="Failed">Whether a record failed; it is sent again first at the next run.</param>
/// <param name="Skipped">Whether another replica was sending this stream: this run did nothing.</param>
public sealed record AuditStreamResult(int Sent, bool Failed, bool Skipped);

/// <summary>
/// Sends the records a stream has not sent yet, in sequence order, from the one after its cursor,
/// and moves the cursor past each record its receiver took. One replica sends a stream at a time,
/// under a PostgreSQL advisory lock held by the run's transaction. A record that fails stops the
/// run and is sent first at the next one: every record is sent at least once, none skipped.
/// </summary>
public sealed partial class AuditStreamer(
    AuditDbContext db,
    IEnumerable<IAuditSink> streams,
    IOptions<AuditStreamOptions> options,
    TimeProvider clock,
    ILogger<AuditStreamer> logger)
{
    /// <summary>Sends up to a batch of the records <paramref name="streamName"/> has not sent yet.</summary>
    /// <exception cref="InvalidOperationException">No configured stream has this name.</exception>
    public async Task<AuditStreamResult> SendAsync(string streamName, CancellationToken cancellationToken)
    {
        var stream = streams.SingleOrDefault(candidate => candidate.Name == streamName && candidate.IsConfigured)
            ?? throw new InvalidOperationException($"The audit stream '{streamName}' is not configured.");
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var locked = await db.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey(stream.Name)}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!locked)
        {
            return new AuditStreamResult(0, Failed: false, Skipped: true);
        }

        var cursor = await CursorAsync(db, stream.Name, cancellationToken);
        var batch = await db.Records.AsNoTracking()
            .Where(record => record.Sequence > cursor)
            .OrderBy(record => record.Sequence)
            .Take(options.Value.BatchSize)
            .ToListAsync(cancellationToken);
        if (batch.Count == 0)
        {
            return new AuditStreamResult(0, Failed: false, Skipped: false);
        }

        var (sent, last, failed) = (0, cursor, false);
        try
        {
            await using var connection = await stream.OpenAsync(cancellationToken);
            foreach (var record in batch)
            {
                await connection.SendAsync(record, cancellationToken);
                last = record.Sequence;
                sent++;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The exception's type and message only: never the record, the URL or a secret.
            LogSendFailed(stream.Name, last + 1, exception.GetType().Name, exception.Message);
            failed = true;
        }

        if (sent > 0)
        {
            var now = clock.GetUtcNow();
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO audit.stream_cursors ("Stream", "Sequence", "SentAt") VALUES ({stream.Name}, {last}, {now})
                ON CONFLICT ("Stream") DO UPDATE SET "Sequence" = GREATEST(audit.stream_cursors."Sequence", EXCLUDED."Sequence"), "SentAt" = EXCLUDED."SentAt"
                """,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new AuditStreamResult(sent, failed, Skipped: false);
    }

    /// <summary>The sequence number of the last record <paramref name="streamName"/> sent; 0 before its first.</summary>
    internal static async Task<long> CursorAsync(AuditDbContext db, string streamName, CancellationToken cancellationToken)
        => await db.StreamCursors.AsNoTracking()
            .Where(cursor => cursor.Stream == streamName)
            .Select(cursor => (long?)cursor.Sequence)
            .SingleOrDefaultAsync(cancellationToken) ?? 0;

    /// <summary>The advisory lock that one replica holds while it sends <paramref name="streamName"/>.</summary>
    internal static long LockKey(string streamName)
        => BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes($"grant.audit.stream.{streamName}")), 0);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit stream {Stream} failed to send record {Sequence} ({ExceptionType}: {Reason}); the next run sends it again.")]
    private partial void LogSendFailed(string stream, long sequence, string exceptionType, string reason);
}

/// <summary>
/// Reports the streams degraded when one has not sent a record recorded more than
/// <see cref="AuditStreamOptions.LagWarning"/> ago: its receiver is down, or no replica sends it.
/// </summary>
public sealed class AuditStreamHealthCheck(AuditDbContext db, IOptions<AuditStreamOptions> options, TimeProvider clock) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var before = clock.GetUtcNow() - settings.LagWarning;
        List<string> behind = [];
        foreach (var stream in settings.EnabledStreams)
        {
            var cursor = await AuditStreamer.CursorAsync(db, stream, cancellationToken);
            var oldest = await db.Records.AsNoTracking()
                .Where(record => record.Sequence > cursor)
                .OrderBy(record => record.Sequence)
                .Select(record => new { record.Sequence, record.RecordedAt })
                .FirstOrDefaultAsync(cancellationToken);
            if (oldest is not null && oldest.RecordedAt < before)
            {
                behind.Add($"{stream} has not sent record {oldest.Sequence}, recorded at {oldest.RecordedAt:O}");
            }
        }

        return behind.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded($"Audit streams behind by more than {settings.LagWarning}: {string.Join("; ", behind)}.");
    }
}
