using Microsoft.Extensions.DependencyInjection;

namespace DevPlan.Api.Metrics;

/// <summary>
/// Фоновый расчёт: снимок прогноза на сегодня и синхронизация алертов. Запускается в API,
/// в тестовом окружении не регистрируется — тесты вызывают сервисы явно.
/// </summary>
public sealed partial class MetricsWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<MetricsWorker> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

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
            var snapshots = scope.ServiceProvider.GetRequiredService<ForecastSnapshotService>();
            var saved = await snapshots.CaptureTodayAsync(cancellationToken);
            var alerts = scope.ServiceProvider.GetRequiredService<AlertService>();
            var result = await alerts.SynchronizeAsync(cancellationToken);
            LogCompleted(logger, saved, result.Open, result.Created, result.Resolved);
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
        "Прогноз: сохранено снимков {Snapshots}; алертов открыто {Open}, создано {Created}, закрыто {Resolved}")]
    private static partial void LogCompleted(
        ILogger logger, int snapshots, int open, int created, int resolved);

    [LoggerMessage(LogLevel.Error, "Фоновый расчёт прогноза и алертов завершился ошибкой")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
