namespace DevPlan.Domain.Metrics;

/// <summary>
/// Дневной агрегат по сотруднику, проекту и стадии. Нужен retention: сырые ходы удаляются через
/// 90 дней, а суммы по дням остаются для истории и отчётов.
/// </summary>
public sealed class DailyMetric
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid? ProjectId { get; set; }

    public Guid? StageId { get; set; }

    public DateOnly WorkDate { get; set; }

    public double ActiveSeconds { get; set; }

    public double WaitSeconds { get; set; }

    public double BreakSeconds { get; set; }

    public int ManualMinutes { get; set; }

    public long TokensInput { get; set; }

    public long TokensOutput { get; set; }

    public long TokensCacheCreation { get; set; }

    public long TokensCacheRead { get; set; }

    public int Sessions { get; set; }

    public int Turns { get; set; }

    public int Commits { get; set; }

    public DateTimeOffset ComputedAt { get; set; }

    public long TokensTotal =>
        TokensInput + TokensOutput + TokensCacheCreation + TokensCacheRead;
}
