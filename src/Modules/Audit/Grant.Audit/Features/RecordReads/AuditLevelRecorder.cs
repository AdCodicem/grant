using System.Text.Json.Nodes;
using Grant.Audit.Domain;
using Grant.Audit.Features.Chain;
using Grant.SharedKernel.Auditing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.RecordReads;

/// <summary>Records the audit level in force when the host starts, and whenever the operator changes it.</summary>
internal sealed partial class AuditLevelRecorder(
    IServiceScopeFactory scopes,
    IOptionsMonitor<AuditOptions> options,
    TimeProvider clock,
    ILogger<AuditLevelRecorder> logger) : BackgroundService
{
    /// <summary>The action recorded.</summary>
    public const string Action = "audit.level.set";

    /// <summary>How long it waits before trying again when the trail cannot be written.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var recorded = (AuditLevel?)null;
        using var changed = new SemaphoreSlim(0);
        using var subscription = options.OnChange(_ => changed.Release());
        while (!stoppingToken.IsCancellationRequested)
        {
            var level = options.CurrentValue.Level;
            if (level != recorded)
            {
                try
                {
                    await RecordAsync(level, stoppingToken);
                    recorded = level;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // The schema may not be migrated yet, or the database down: try again.
                    LogLevelNotRecorded(exception, level);
                    await Task.Delay(RetryDelay, clock, stoppingToken);
                    continue;
                }
            }

            await changed.WaitAsync(stoppingToken);
        }
    }

    private async Task RecordAsync(AuditLevel level, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var now = clock.GetUtcNow();
        await scope.ServiceProvider.GetRequiredService<AuditChain>().AppendAsync(
            new AuditDraft(Guid.CreateVersion7(now), now, UserId.System, Action, AuditCategory.Change, AuditOutcome.Succeeded)
            {
                Details = new JsonObject { ["level"] = level == AuditLevel.Reads ? "reads" : "changes" },
            },
            cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit level {Level} could not be recorded yet; the recorder tries again.")]
    private partial void LogLevelNotRecorded(Exception exception, AuditLevel level);
}
