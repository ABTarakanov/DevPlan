using DevPlan.Domain.Metrics;
using DevPlan.Domain.Projects;

namespace DevPlan.Api.Metrics;

/// <summary>Цвет отклонения план / факта: норма, предупреждение, критично или плана нет.</summary>
public enum PlanFactDeviation
{
    OnTrack,
    Warning,
    Critical,
    NoPlan,
}

/// <summary>
/// Формулы план / факта и прогноза из ТЗ 7.5–7.6. Все проценты округляются до двух знаков,
/// ETA ограничивается горизонтом в 365 дней, а нулевой знаменатель даёт null, не бесконечность.
/// </summary>
public static class MetricsMath
{
    public const int ForecastHorizonDays = 365;

    public const int VelocityWindowDays = 14;

    public static decimal? Percent(long? actual, long? planned) =>
        Percent((decimal?)actual, planned);

    public static decimal? Percent(double? actual, decimal? planned) =>
        Percent((decimal?)actual, planned);

    public static decimal? Percent(decimal? actual, decimal? planned)
    {
        if (actual is null || planned is null || planned <= 0)
        {
            return null;
        }

        return decimal.Round(actual.Value / planned.Value * 100m, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Прогресс по шагам; если шагов нет — по токенам, но не выше 100 %.</summary>
    public static decimal? Progress(
        int totalSteps, int completedSteps, long? actualTokens, long? plannedTokens)
    {
        if (totalSteps > 0)
        {
            return decimal.Round(
                completedSteps * 100m / totalSteps, 2, MidpointRounding.AwayFromZero);
        }

        var tokens = Percent(actualTokens, plannedTokens);
        return tokens is null ? null : Math.Min(tokens.Value, 100m);
    }

    /// <summary>Коэффициент вариации дневных токенов: σ / μ; при μ = 0 — null.</summary>
    public static decimal? CoefficientOfVariation(IReadOnlyCollection<long> values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        var mean = values.Average(value => (double)value);
        if (mean <= 0)
        {
            return null;
        }

        var variance = values.Sum(value => Math.Pow(value - mean, 2)) / values.Count;
        return decimal.Round(
            (decimal)(Math.Sqrt(variance) / mean), 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Уверенность: high — не меньше 10 активных дней и вариативность не выше 0,5; low — меньше
    /// 5 дней или вариативность выше 1; остальное — medium.
    /// </summary>
    public static ForecastConfidence Confidence(int activeDays, decimal? variation)
    {
        if (activeDays < 5)
        {
            return ForecastConfidence.Low;
        }

        if (variation is { } value && value > 1m)
        {
            return ForecastConfidence.Low;
        }

        return activeDays >= 10 && variation is { } coefficient && coefficient <= 0.5m
            ? ForecastConfidence.High
            : ForecastConfidence.Medium;
    }

    /// <summary>ETA по дневной скорости; больше горизонта — дата не показывается.</summary>
    public static DateOnly? EtaFromDailyVelocity(
        double dailyVelocity,
        double remaining,
        DateOnly today,
        out bool beyondHorizon)
    {
        beyondHorizon = false;
        if (remaining <= 0)
        {
            return today;
        }

        if (dailyVelocity <= 0)
        {
            return null;
        }

        var days = (int)Math.Ceiling(remaining / dailyVelocity);
        if (days > ForecastHorizonDays)
        {
            beyondHorizon = true;
            return null;
        }

        return today.AddDays(Math.Max(days, 0));
    }

    /// <summary>Светофор стадии по ТЗ 7.6. Закрытая стадия всегда done, без срока — no_due.</summary>
    public static StageHealth Health(
        StageStatus status,
        DateOnly? dueDate,
        DateOnly? etaDate,
        bool beyondHorizon,
        decimal? progress,
        DateOnly today,
        int atRiskDays)
    {
        if (IsClosed(status))
        {
            return StageHealth.Done;
        }

        if (dueDate is null)
        {
            return StageHealth.NoDue;
        }

        if (dueDate.Value < today && (progress is null || progress < 100m))
        {
            return StageHealth.Overdue;
        }

        if (beyondHorizon || etaDate is null)
        {
            return etaDate is null && !beyondHorizon ? StageHealth.NoData : StageHealth.Overdue;
        }

        if (etaDate.Value > dueDate.Value.AddDays(Math.Max(atRiskDays, 0)))
        {
            return StageHealth.Overdue;
        }

        return etaDate.Value > dueDate.Value ? StageHealth.AtRisk : StageHealth.OnTrack;
    }

    /// <summary>Отклонение процента исполнения от порогов организации.</summary>
    public static PlanFactDeviation Deviation(
        decimal? percent, decimal warningPercent, decimal criticalPercent)
    {
        if (percent is null)
        {
            return PlanFactDeviation.NoPlan;
        }

        if (percent >= criticalPercent)
        {
            return PlanFactDeviation.Critical;
        }

        return percent >= warningPercent
            ? PlanFactDeviation.Warning
            : PlanFactDeviation.OnTrack;
    }

    public static bool IsClosed(StageStatus status) =>
        status is StageStatus.Closed or StageStatus.PartiallyClosed or StageStatus.Cancelled;
}
