using Grant.Access.Domain;
using Grant.Access.Features.Requests;
using Grant.Access.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Access.Features.SweepRequests;

/// <summary>
/// Records the lapses and expiries the clock already decided, so that their events reach the history
/// and the people they concern. Safe with several replicas: each request is saved against its row
/// version, so a request another replica recorded first is skipped.
/// </summary>
/// <param name="BatchSize">The most requests of each kind recorded in one run.</param>
public sealed record SweepRequests(int BatchSize = 100) : ICommand<SweepResult>;

/// <summary>What a sweep recorded.</summary>
/// <param name="Lapsed">Requests recorded lapsed.</param>
/// <param name="Expired">Grants recorded expired.</param>
public sealed record SweepResult(int Lapsed, int Expired);

/// <summary>Handles <see cref="SweepRequests"/>.</summary>
public sealed class SweepRequestsHandler(AccessDbContext db, TimeProvider clock) : ICommandHandler<SweepRequests, SweepResult>
{
    /// <inheritdoc />
    public async ValueTask<SweepResult> Handle(SweepRequests command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var lapsing = await db.Requests.AsNoTracking()
            .Where(request => request.Status == RequestStatus.Pending && request.LapsesAt <= now)
            .OrderBy(request => request.LapsesAt)
            .Select(request => request.Id)
            .Take(command.BatchSize)
            .ToListAsync(cancellationToken);
        var lapsed = await RecordEachAsync(lapsing, request => request.RecordLapse(now), cancellationToken);

        var expiring = await db.Requests.AsNoTracking()
            .Where(request => request.Status == RequestStatus.Approved && request.ClosedAs == null && request.GrantEnd <= now)
            .OrderBy(request => request.GrantEnd)
            .Select(request => request.Id)
            .Take(command.BatchSize)
            .ToListAsync(cancellationToken);
        var expired = await RecordEachAsync(expiring, request => request.RecordExpiry(now), cancellationToken);
        return new SweepResult(lapsed, expired);
    }

    // One request at a time, each against its row version: a conflict skips that request only.
    private async Task<int> RecordEachAsync(List<AccessRequestId> ids, Func<AccessRequest, bool> record, CancellationToken cancellationToken)
    {
        var recorded = 0;
        foreach (var id in ids)
        {
            try
            {
                if (await db.FindRequestAsync(id, cancellationToken) is { } request && record(request))
                {
                    await db.SaveChangesAsync(cancellationToken);
                    recorded++;
                }
            }
            catch (DbUpdateException exception) when (RequestSaves.IsConcurrentChange(exception))
            {
                // Another replica, or a person, changed it first: nothing to record twice.
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }

        return recorded;
    }
}

/// <summary>Runs <see cref="SweepRequests"/> every <see cref="AccessOptions.SweepInterval"/>, unless switched off.</summary>
internal sealed partial class RequestSweeper(
    IServiceScopeFactory scopes,
    IOptions<AccessOptions> options,
    TimeProvider clock,
    ILogger<RequestSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.SweepEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.SweepInterval, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SweepRequests(), stoppingToken);
                if (result.Lapsed + result.Expired > 0)
                {
                    LogSwept(result.Lapsed, result.Expired);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The next run retries: a failed sweep loses nothing, reads derive the states anyway.
                LogSweepFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Recorded {Lapsed} lapsed requests and {Expired} expired grants.")]
    private partial void LogSwept(int lapsed, int expired);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sweep of requests failed; the next run retries.")]
    private partial void LogSweepFailed(Exception exception);
}
