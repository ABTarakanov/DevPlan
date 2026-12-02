using Microsoft.Extensions.DependencyInjection;

namespace DevPlan.Api.Retention;

/// <summary>
/// Плановая очистка раз в сутки. Первый запуск — с задержкой после старта, чтобы не тормозить
/// подъём API; в окружении Testing не регистрируется, тесты вызывают <see cref="RetentionService"/> явно.
/// </summary>
public sealed partial class RetentionWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<RetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);
                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Штатная остановка API.
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var retention = scope.ServiceProvider.GetRequiredService<RetentionService>();
            var result = await retention.RunAsync(actorId: null, cancellationToken);
            LogCompleted(
                logger,
                result.AggregatedDailyMetrics,
                result.DeletedTurns,
                result.DeletedSessions,
                result.DeletedCommits,
                result.DeletedForecastSnapshots,
                result.DeletedAuditEntries,
                result.DeletedIngestBatches,
                result.DeletedAlerts);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogFailed(logger, exception);
        }
    }

    [LoggerMessage(LogLevel.Information,
        "Очистка по срокам: агрегировано {Aggregated}, ходов {Turns}, сессий {Sessions}, " +
        "коммитов {Commits}, снимков {Snapshots}, аудита {AuditEntries}, ingest {IngestBatches}, " +
        "алертов {Alerts}")]
    private static partial void LogCompleted(
        ILogger logger,
        int aggregated,
        int turns,
        int sessions,
        int commits,
        int snapshots,
        int auditEntries,
        int ingestBatches,
        int alerts);

    [LoggerMessage(LogLevel.Error, "Плановая очистка по срокам завершилась ошибкой")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
