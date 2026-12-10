using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Grant.Audit.Features.Streams;

/// <summary>
/// Runs <see cref="AuditStreamer"/> for each configured stream, every <see cref="AuditStreamOptions.Interval"/>
/// until it has sent every record, and further apart while its receiver fails (up to five minutes),
/// unless switched off. Each stream runs on its own, so a receiver that is down delays only its stream.
/// </summary>
internal sealed partial class AuditStreamService(
    IServiceScopeFactory scopes,
    IOptions<AuditStreamOptions> options,
    TimeProvider clock,
    ILogger<AuditStreamService> logger) : BackgroundService
{
    /// <summary>The longest wait between two runs of a failing stream.</summary>
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        return settings.SendEnabled
            ? Task.WhenAll(settings.EnabledStreams.Select(stream => RunAsync(stream, settings, stoppingToken)))
            : Task.CompletedTask;
    }

    private async Task RunAsync(string stream, AuditStreamOptions settings, CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                AuditStreamResult result;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    result = await scope.ServiceProvider.GetRequiredService<AuditStreamer>().SendAsync(stream, stoppingToken);
                }
                while (!result.Failed && !result.Skipped && result.Sent == settings.BatchSize);
                failures = result.Failed ? failures + 1 : 0;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The database may be down: the cursor keeps every record not sent.
                LogRunFailed(exception, stream);
                failures++;
            }

            try
            {
                await Task.Delay(Backoff(settings.Interval, failures), clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>The wait before the next run: the interval, doubled at each failure in a row, up to five minutes (or the interval, if longer).</summary>
    internal static TimeSpan Backoff(TimeSpan interval, int failures)
    {
        var wait = interval * Math.Pow(2, Math.Min(failures, 16));
        return wait <= MaxBackoff ? wait : interval > MaxBackoff ? interval : MaxBackoff;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Running the audit stream {Stream} failed; the next run retries.")]
    private partial void LogRunFailed(Exception exception, string stream);
}
