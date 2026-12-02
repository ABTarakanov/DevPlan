using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;

namespace DevPlan.Api.Dashboard;

/// <summary>
/// Короткий кэш обзора. Обзор собирает план / факт, занятость команды, алерты и счётчики —
/// при 50 одновременных пользователях это один и тот же срез. Кэш живёт 30 секунд; в
/// <c>Testing</c> выключен, чтобы тесты видели изменения сразу. Ключ учитывает право управления:
/// разработчик и наблюдатель получают другой набор полей занятости, чем тимлид.
/// </summary>
public sealed class DashboardCache(IHostEnvironment environment, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.Ordinal);

    // Полосатые блокировки: не держим семафор на каждый возможный ключ.
    private readonly SemaphoreSlim[] gates =
        Enumerable.Range(0, 8).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private readonly bool enabled = !environment.IsEnvironment("Testing");

    public async Task<DashboardResponse> GetOrCreateAsync(
        string key,
        Func<Task<DashboardResponse>> factory,
        CancellationToken cancellationToken)
    {
        if (!enabled)
        {
            return await factory();
        }

        if (TryGet(key, out var cached))
        {
            return cached;
        }

        // Один расчёт на ключ: остальные ждут результат, а не повторяют тот же обзор.
        var gate = gates[(uint)key.GetHashCode() % (uint)gates.Length];
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (TryGet(key, out cached))
            {
                return cached;
            }

            var value = await factory();
            entries[key] = new Entry(value, clock.GetUtcNow().Add(Lifetime));
            return value;
        }
        finally
        {
            gate.Release();
        }
    }

    private bool TryGet(string key, out DashboardResponse value)
    {
        if (entries.TryGetValue(key, out var entry) && entry.ExpiresAt > clock.GetUtcNow())
        {
            value = entry.Value;
            return true;
        }

        value = null!;
        return false;
    }

    private sealed record Entry(DashboardResponse Value, DateTimeOffset ExpiresAt);
}
