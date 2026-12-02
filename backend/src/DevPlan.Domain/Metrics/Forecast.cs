namespace DevPlan.Domain.Metrics;

/// <summary>Метод прогноза: шаги плана, токены или закрытая стадия.</summary>
public enum ForecastMethod
{
    Steps,
    Tokens,
    Closed,
    NoData,
}

/// <summary>Уверенность прогноза по числу активных дней и вариативности токенов.</summary>
public enum ForecastConfidence
{
    Low,
    Medium,
    High,
}

/// <summary>Светофор стадии для план / факта и дашборда.</summary>
public enum StageHealth
{
    OnTrack,
    AtRisk,
    Overdue,
    NoDue,
    Done,
    NoData,
}

/// <summary>
/// Ежедневный снимок прогноза. Снимок уникален по стадии и дате: повторный расчёт за тот же день
/// обновляет запись, а не создаёт дубль.
/// </summary>
public sealed class ForecastSnapshot
{
    public const int ExplanationMaxLength = 2000;

    public Guid Id { get; set; }

    public Guid StageId { get; set; }

    public DateOnly SnapshotDate { get; set; }

    public DateTimeOffset ComputedAt { get; set; }

    public ForecastMethod Method { get; set; }

    public DateOnly? EtaDate { get; set; }

    /// <summary>По текущей скорости завершение позже горизонта в 365 дней.</summary>
    public bool BeyondHorizon { get; set; }

    public int? RemainingSteps { get; set; }

    public long? RemainingTokens { get; set; }

    public decimal? Velocity { get; set; }

    public ForecastConfidence Confidence { get; set; }

    public StageHealth Health { get; set; }

    public string Explanation { get; set; } = "";
}
