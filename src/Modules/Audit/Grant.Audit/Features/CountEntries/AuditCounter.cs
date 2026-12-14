using System.Text.Json.Nodes;
using Grant.Audit.Contracts;
using Grant.Audit.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.CountEntries;

/// <summary>
/// Counts entries in memory, per client address, action and reason, and writes one record for
/// each when flushed: the first entry counted, with <c>count</c> (how many calls it stands for)
/// and <c>lastAt</c> (when the last one happened) added to its details. Beyond
/// <see cref="MaxSources"/> client addresses in one interval, the others share one record per
/// action and reason, with no client address and <c>otherSources</c> set: the number of records
/// stays bounded, whatever the number of calls or of addresses. Each replica counts its own calls.
/// </summary>
public sealed class AuditCounter(IServiceScopeFactory scopes) : IAuditCounter
{
    /// <summary>The most client addresses counted apart in one interval.</summary>
    public const int MaxSources = 10_000;

    private readonly Lock _gate = new();
    private Dictionary<CountKey, Tally> _tallies = [];

    /// <inheritdoc />
    public void Count(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var tally = new Tally(entry, 1, entry.OccurredAt);
        lock (_gate)
        {
            Merge(_tallies, new CountKey(entry.Source?.ClientAddress, entry.Action, entry.Reason, OtherSources: false), tally);
        }
    }

    /// <summary>
    /// Writes one record for each tally counted since the last flush and starts a new interval. A
    /// tally that cannot be written is counted again, with the calls counted since, and the
    /// exception is thrown.
    /// </summary>
    /// <returns>How many records were written.</returns>
    public async Task<int> FlushAsync(CancellationToken cancellationToken)
    {
        List<KeyValuePair<CountKey, Tally>> pending;
        lock (_gate)
        {
            if (_tallies.Count == 0)
            {
                return 0;
            }

            pending = [.. _tallies];
            _tallies = [];
        }

        var written = 0;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var trail = scope.ServiceProvider.GetRequiredService<IAuditTrail>();
            foreach (var (key, tally) in pending)
            {
                await trail.AppendAsync(tally.ToEntry(key.OtherSources), cancellationToken);
                written++;
            }
        }
        catch
        {
            lock (_gate)
            {
                foreach (var (key, tally) in pending.Skip(written))
                {
                    Merge(_tallies, key, tally);
                }
            }

            throw;
        }

        return written;
    }

    /// <summary>Forgets every tally counted since the last flush.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _tallies = [];
        }
    }

    private static void Merge(Dictionary<CountKey, Tally> tallies, CountKey key, Tally tally)
    {
        if (!tallies.ContainsKey(key) && tallies.Count >= MaxSources)
        {
            key = key with { ClientAddress = null, OtherSources = true };
        }

        tallies[key] = tallies.TryGetValue(key, out var current) ? current.With(tally) : tally;
    }

    private readonly record struct CountKey(string? ClientAddress, string Action, string? Reason, bool OtherSources);

    /// <summary>The first entry counted, how many were counted, and when the last one happened.</summary>
    private sealed record Tally(AuditEntry First, long Count, DateTimeOffset LastAt)
    {
        public Tally With(Tally other) => new(
            other.First.OccurredAt < First.OccurredAt ? other.First : First,
            Count + other.Count,
            other.LastAt > LastAt ? other.LastAt : LastAt);

        public AuditEntry ToEntry(bool otherSources)
        {
            var details = First.Details?.DeepClone().AsObject() ?? [];
            details["count"] = Count;
            details["lastAt"] = AuditRecord.Format(LastAt);
            if (otherSources)
            {
                details["otherSources"] = true;
            }

            return First with
            {
                Details = details,
                Source = otherSources && First.Source is { } source ? source with { ClientAddress = null } : First.Source,
            };
        }
    }
}

/// <summary>
/// Flushes <see cref="AuditCounter"/> every <see cref="AuditOptions.CountInterval"/>, unless
/// switched off, and once more when the host stops.
/// </summary>
internal sealed partial class AuditCounterFlusher(
    AuditCounter counter,
    IOptions<AuditOptions> options,
    TimeProvider clock,
    ILogger<AuditCounterFlusher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.CountFlushEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.CountInterval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await FlushAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: StopAsync writes what is left.
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FlushAsync(cancellationToken);
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        try
        {
            await counter.FlushAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFlushFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The counted audit entries could not be written; they are kept for the next interval.")]
    private partial void LogFlushFailed(Exception exception);
}
