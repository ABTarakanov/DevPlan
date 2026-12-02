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

    public DateTimeOffset CreatedAt { get; set; } = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
}
