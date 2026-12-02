using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;

namespace DevPlan.Api.Metrics;

/// <summary>
/// Короткий кэш расчёта план / факта. Один и тот же срез (обзор, таблица план / факта) запрашивают
/// все пользователи; без кэша каждый запрос заново читает ходы, коммиты и планы. Кэш живёт 10 секунд:
/// данные ingest приходят раз в минуту, поэтому задержка не влияет на решения, но снимает повторный
/// расчёт при 50 одновременных пользователях. В окружении <c>Testing</c> кэш выключен, чтобы тесты
/// видели изменения сразу после записи.
/// </summary>
public sealed class PlanFactCache(IHostEnvironment environment, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);

    /// <summary>Предел числа срезов: защищает память от потока случайных project/stage id.</summary>
    private const int MaxEntries = 128;

    private readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.Ordinal);

    // Полосатые блокировки: ключей может быть много, отдельный семафор на каждый копил бы память.
    private readonly SemaphoreSlim[] gates =
        Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private readonly bool enabled = !environment.IsEnvironment("Testing");

    public bool Enabled => enabled;

    public async Task<PlanFactComputation> GetOrCreateAsync(
        string key,
        Func<Task<PlanFactComputation>> factory,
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

        // Один расчёт на ключ: остальные ждут результат, а не повторяют те же запросы к базе.
        var gate = gates[(uint)key.GetHashCode() % (uint)gates.Length];
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (TryGet(key, out cached))
            {
                return cached;
            }

            var value = await factory();
            Store(key, value);
            return value;
        }
        finally
        {
            gate.Release();
        }
    }

    private void Store(string key, PlanFactComputation value)
    {
        if (entries.Count >= MaxEntries)
        {
            var now = clock.GetUtcNow();
            foreach (var item in entries)
            {
                if (item.Value.ExpiresAt <= now)
                {
                    entries.TryRemove(item.Key, out _);
                }
            }
        }

        if (entries.Count < MaxEntries)
        {
            entries[key] = new Entry(value, clock.GetUtcNow().Add(Lifetime));
        }
    }

    private bool TryGet(string key, out PlanFactComputation value)
    {
        if (entries.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAt > clock.GetUtcNow())
            {
                value = entry.Value;
                return true;
            }

            entries.TryRemove(key, out _);
        }

        value = null!;
        return false;
    }

    private sealed record Entry(PlanFactComputation Value, DateTimeOffset ExpiresAt);
}
