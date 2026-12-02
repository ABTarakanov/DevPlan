namespace DevPlan.Domain.Organizations;

/// <summary>
/// Организация — tenant DevPlan. В MVP одна организация; поле нужно, чтобы данные и права
/// не пришлось перестраивать при переходе к нескольким компаниям.
/// </summary>
public class Organization
{
    /// <summary>Идентификатор организации по умолчанию (сид первой миграции).</summary>
    public static readonly Guid DefaultId = new("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");

    public const decimal DefaultPlanFactWarningPercent = 110m;

    public const decimal DefaultPlanFactCriticalPercent = 130m;

    public const int DefaultAtRiskDays = 7;

    public const int DefaultIdleStageDays = 3;

    public const int DefaultAgentOfflineHours = 24;

    public const decimal DefaultTokenSpikeMultiplier = 2.5m;

    public const long DefaultTokenSpikeMinTokens = 1_000_000;

    public const int DefaultRetentionTurnsDays = 90;

    public const int DefaultRetentionSessionsMonths = 24;

    public const int DefaultRetentionCommitsMonths = 24;

    public const int DefaultRetentionDailyMetricsMonths = 36;

    public const int DefaultRetentionForecastMonths = 24;

    public const int DefaultRetentionAuditMonths = 24;

    public const int DefaultRetentionIngestDays = 30;

    public const int DefaultRetentionAlertsMonths = 12;

    public Guid Id { get; set; }

    public string Name { get; set; } = "DevPlan";

    /// <summary>Часовой пояс организации в формате IANA.</summary>
    public string TimeZone { get; set; } = "Europe/Moscow";

    /// <summary>Отклонение плана / факта, после которого строка становится жёлтой.</summary>
    public decimal PlanFactWarningPercent { get; set; } = DefaultPlanFactWarningPercent;

    /// <summary>Отклонение плана / факта, после которого строка становится красной.</summary>
    public decimal PlanFactCriticalPercent { get; set; } = DefaultPlanFactCriticalPercent;

    /// <summary>Сколько дней опоздания ETA относительно срока ещё считается риском, а не просрочкой.</summary>
    public int AtRiskDays { get; set; } = DefaultAtRiskDays;

    /// <summary>Сколько дней без активности в работе считается простоем.</summary>
    public int IdleStageDays { get; set; } = DefaultIdleStageDays;

    /// <summary>Через сколько часов без heartbeat агент считается офлайн для алерта.</summary>
    public int AgentOfflineHours { get; set; } = DefaultAgentOfflineHours;

    /// <summary>Во сколько раз дневные токены должны превысить средний уровень для алерта.</summary>
    public decimal TokenSpikeMultiplier { get; set; } = DefaultTokenSpikeMultiplier;

    /// <summary>Минимум токенов за день, ниже которого всплеск не считается значимым.</summary>
    public long TokenSpikeMinTokens { get; set; } = DefaultTokenSpikeMinTokens;

    /// <summary>Срок хранения сырых ходов; перед удалением агрегируются в <c>daily_metrics</c>.</summary>
    public int RetentionTurnsDays { get; set; } = DefaultRetentionTurnsDays;

    /// <summary>Срок хранения сессий, месяцев.</summary>
    public int RetentionSessionsMonths { get; set; } = DefaultRetentionSessionsMonths;

    /// <summary>Срок хранения коммитов, месяцев.</summary>
    public int RetentionCommitsMonths { get; set; } = DefaultRetentionCommitsMonths;

    /// <summary>Срок хранения дневных агрегатов, месяцев.</summary>
    public int RetentionDailyMetricsMonths { get; set; } = DefaultRetentionDailyMetricsMonths;

    /// <summary>Срок хранения снимков прогноза, месяцев.</summary>
    public int RetentionForecastMonths { get; set; } = DefaultRetentionForecastMonths;

    /// <summary>Срок хранения аудита, месяцев.</summary>
    public int RetentionAuditMonths { get; set; } = DefaultRetentionAuditMonths;

    /// <summary>Срок хранения принятых ingest-батчей и событий, дней.</summary>
    public int RetentionIngestDays { get; set; } = DefaultRetentionIngestDays;

    /// <summary>Срок хранения закрытых алертов, месяцев.</summary>
    public int RetentionAlertsMonths { get; set; } = DefaultRetentionAlertsMonths;

    public DateTimeOffset CreatedAt { get; set; } = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
}
