using Microsoft.EntityFrameworkCore;

namespace DevPlan.Infrastructure.Data;

/// <summary>
/// Транзакционные блокировки PostgreSQL по строковому ключу. Нужны там, где две операции меняют одну строку
/// и история не должна разойтись со значением (настройки доступа).
/// </summary>
public static class DatabaseLocks
{
    public static Task LockAsync(DevPlanDbContext db, string key, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"select pg_advisory_xact_lock(hashtextextended({key}, 0))",
            cancellationToken);
}
