using System.ComponentModel.DataAnnotations;

namespace DevPlan.Api.Retention;

/// <summary>Сроки хранения данных организации (ТЗ 8.4).</summary>
public sealed record RetentionSettings(
    int TurnsDays,
    int SessionsMonths,
    int CommitsMonths,
    int DailyMetricsMonths,
    int ForecastMonths,
    int AuditMonths,
    int IngestDays,
    int AlertsMonths);

/// <summary>Полная замена сроков хранения; доступна администратору.</summary>
public sealed record UpdateRetentionSettingsRequest
{
    [Range(7, 3650)]
    public int TurnsDays { get; init; } = 90;

    [Range(1, 120)]
    public int SessionsMonths { get; init; } = 24;

    [Range(1, 120)]
    public int CommitsMonths { get; init; } = 24;

    [Range(1, 120)]
    public int DailyMetricsMonths { get; init; } = 36;

    [Range(1, 120)]
    public int ForecastMonths { get; init; } = 24;

    [Range(1, 120)]
    public int AuditMonths { get; init; } = 24;

    [Range(1, 365)]
    public int IngestDays { get; init; } = 30;

    [Range(1, 120)]
    public int AlertsMonths { get; init; } = 12;
}

/// <summary>Что сделала плановая очистка. Нули — удалять было нечего.</summary>
public sealed record RetentionCleanupResult(
    int AggregatedDailyMetrics,
    int DeletedTurns,
    int DeletedSessions,
    int DeletedCommits,
    int DeletedForecastSnapshots,
    int DeletedAuditEntries,
    int DeletedIngestBatches,
    int DeletedIngestEvents,
    int DeletedAlerts);

/// <summary>Результат ручного запуска очистки с экрана администратора.</summary>
public sealed record RetentionRunResponse(
    DateTimeOffset RanAt,
    RetentionSettings Settings,
    RetentionCleanupResult Result);
