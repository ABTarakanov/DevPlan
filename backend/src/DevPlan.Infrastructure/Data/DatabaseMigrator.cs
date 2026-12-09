using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevPlan.Infrastructure.Data;

/// <summary>
/// Применение миграций с повтором: PostgreSQL в Docker Compose может быть ещё не готов,
/// когда API уже стартовал. Без повтора процесс падает с <c>57P03: the database system is starting up</c>,
/// и агенты видят недоступный сервер.
/// </summary>
public static class DatabaseMigrator
{
    public const int DefaultAttempts = 12;

    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(5);

    public static Task MigrateWithRetryAsync(
        DevPlanDbContext db,
        ILogger logger,
        CancellationToken cancellationToken = default) =>
        MigrateWithRetryAsync(
            token => db.Database.MigrateAsync(token),
            logger,
            DefaultAttempts,
            DefaultDelay,
            cancellationToken);

    public static async Task MigrateWithRetryAsync(
        Func<CancellationToken, Task> migrate,
        ILogger logger,
        int attempts = DefaultAttempts,
        TimeSpan? delay = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        var pause = delay ?? DefaultDelay;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await migrate(cancellationToken);
                return;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (attempt < attempts)
            {
                logger.LogWarning(
                    exception,
                    "База данных ещё не готова (попытка {Attempt}/{Attempts}); повтор через {DelaySeconds:0} с.",
                    attempt,
                    attempts,
                    pause.TotalSeconds);
                await Task.Delay(pause, cancellationToken);
            }
        }
    }
}
