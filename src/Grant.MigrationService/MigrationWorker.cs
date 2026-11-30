using Grant.SharedKernel.Persistence;

namespace Grant.MigrationService;

/// <summary>Migrates each module's schema in turn, then stops the application.</summary>
internal sealed partial class MigrationWorker(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    ILogger<MigrationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            foreach (var database in scope.ServiceProvider.GetServices<IModuleDatabase>())
            {
                LogMigrating(database.Schema);
                await database.MigrateAsync(stoppingToken);
            }

            LogDone();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception);
            Environment.ExitCode = 1;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Migrating schema {Schema}")]
    private partial void LogMigrating(string schema);

    [LoggerMessage(Level = LogLevel.Information, Message = "Every schema is up to date")]
    private partial void LogDone();

    [LoggerMessage(Level = LogLevel.Critical, Message = "Migration failed")]
    private partial void LogFailed(Exception exception);
}
