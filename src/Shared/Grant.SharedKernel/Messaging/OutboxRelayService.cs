using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.SharedKernel.Messaging;

/// <summary>
/// Runs <see cref="OutboxRelay{TContext}"/> every <see cref="OutboxOptions.RelayInterval"/>, until
/// the outbox holds nothing due, unless switched off.
/// </summary>
internal sealed partial class OutboxRelayService<TContext>(
    IServiceScopeFactory scopes,
    IOptions<OutboxOptions> options,
    TimeProvider clock,
    ILogger<OutboxRelayService<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.RelayEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.RelayInterval, clock);
        do
        {
            try
            {
                OutboxRelayResult result;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    result = await scope.ServiceProvider.GetRequiredService<OutboxRelay<TContext>>().RelayAsync(stoppingToken);
                }
                while (!result.Failed && !result.Skipped && result.Relayed == options.Value.BatchSize);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The next run retries: the outbox keeps every event not relayed.
                LogRunFailed(exception, typeof(TContext).Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Relaying the outbox of {Context} failed; the next run retries.")]
    private partial void LogRunFailed(Exception exception, string context);
}
