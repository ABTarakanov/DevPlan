using System.ComponentModel.DataAnnotations;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Projects;

namespace DevPlan.Api.Metrics;

/// <summary>Пороги организации: цвет отклонения, риск, простой, офлайн агента и всплеск токенов.</summary>
public sealed record ForecastThresholds(
    decimal PlanFactWarningPercent,
    decimal PlanFactCriticalPercent,
    int AtRiskDays,
    int IdleStageDays,
    int AgentOfflineHours,
    decimal TokenSpikeMultiplier,
    long TokenSpikeMinTokens);

/// <summary>Плановая часть строки: baseline-план стадии и прогресс по его шагам.</summary>
public sealed record PlanFactPlan(
    bool HasPlan,
    int? Version,
    bool IsBaseline,
    DateOnly? DueDate,
    long? PlannedTokens,
    PlannedTokensBasis? PlannedTokensBasis,
    decimal? PlannedActiveHours,
    decimal? PlannedPeopleHours,
    int? PlannedCalendarDays,
    int TotalSteps,
    int CompletedSteps,
    decimal? ProgressPercent);

/// <summary>Фактическая часть строки: токены в базе плана, активные и человеко-часы, календарь.</summary>
public sealed record PlanFactActual(
    long TokensTotal,
    long TokensInPlanBasis,
    long TokensInput,
    long TokensOutput,
    long TokensCacheCreation,
    long TokensCacheRead,
    double ActiveSeconds,
    decimal ActiveHours,
    int ManualMinutes,
    decimal PeopleHours,
    int Sessions,
    int Turns,
    int Commits,
    DateOnly? FirstActivityDate,
    DateOnly? LastActivityDate,
    DateTimeOffset? LastActivityAt,
    int? ActualCalendarDays);

/// <summary>Отклонение факта от плана: абсолютное, процент исполнения и цвет по порогам.</summary>
public sealed record PlanFactVariance(
    long? Tokens,
    decimal? TokensPercent,
    decimal? ActiveHours,
    decimal? ActivePercent,
    decimal? PeopleHours,
    decimal? PeoplePercent,
    int? CalendarDays,
    PlanFactDeviation Deviation);

/// <summary>Прогноз стадии: метод, ETA, уверенность, health и объяснение.</summary>
public sealed record StageForecastItem(
    Guid StageId,
    string StageKey,
    string StageTitle,
    StageStatus Status,
    DateOnly? DueDate,
    DateOnly? EtaDate,
    bool BeyondHorizon,
    ForecastMethod Method,
    ForecastConfidence Confidence,
    StageHealth Health,
    string Explanation,
    int? RemainingSteps,
    long? RemainingTokens,
    decimal? Velocity,
    decimal? ProgressPercent,
    int ActiveDays14,
    decimal? TokenVariation);

public sealed record ForecastSnapshotItem(
    Guid Id,
    DateOnly SnapshotDate,
    DateTimeOffset ComputedAt,
    ForecastMethod Method,
    DateOnly? EtaDate,
    bool BeyondHorizon,
    int? RemainingSteps,
    long? RemainingTokens,
    decimal? Velocity,
    ForecastConfidence Confidence,
    StageHealth Health,
    string Explanation);

/// <summary>Строка таблицы план / факт по стадии.</summary>
public sealed record PlanFactRow(
    Guid StageId,
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    string StageKey,
    int? StageNumber,
    string StageTitle,
    StageStatus StageStatus,
    Guid? OwnerId,
    string? OwnerName,
    DateOnly? PlannedStart,
    DateOnly? PlannedEnd,
    DateTimeOffset? ActualStart,
    DateTimeOffset? ActualEnd,
    DateTimeOffset CreatedAt,
    PlanFactPlan Plan,
    PlanFactActual Actual,
    PlanFactVariance Variance,
    StageForecastItem Forecast);

public sealed record PlanFactSummary(
    int TotalStages,
    int OnTrack,
    int AtRisk,
    int Overdue,
    int NoDue,
    int NoData,
    int Done,
    int CriticalDeviations,
    long PlannedTokens,
    long ActualTokens,
    decimal? TokensPercent);

public sealed record PlanFactResponse(
    DateTimeOffset GeneratedAt,
    Guid? ProjectId,
    bool IncludeClosed,
    ForecastThresholds Thresholds,
    IReadOnlyList<PlanFactRow> Rows,
    PlanFactSummary Summary);

/// <summary>Строка ответа прогноза: проект, стадия и сам прогноз.</summary>
public sealed record ForecastStageItem(
    Guid StageId,
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    string StageKey,
    int? StageNumber,
    string StageTitle,
    StageStatus StageStatus,
    Guid? OwnerId,
    string? OwnerName,
    StageForecastItem Forecast);

public sealed record ForecastResponse(
    DateTimeOffset GeneratedAt,
    Guid? ProjectId,
    Guid? StageId,
    ForecastThresholds Thresholds,
    IReadOnlyList<ForecastStageItem> Stages,
    IReadOnlyList<ForecastSnapshotItem> History);

/// <summary>Полная замена порогов прогноза; доступна администратору.</summary>
public sealed record UpdateForecastSettingsRequest
{
    [Range(0, 100000)]
    public decimal PlanFactWarningPercent { get; init; } = 110m;

    [Range(0, 100000)]
    public decimal PlanFactCriticalPercent { get; init; } = 130m;

    [Range(0, 365)]
    public int AtRiskDays { get; init; } = 7;

    [Range(1, 365)]
    public int IdleStageDays { get; init; } = 3;

    [Range(1, 8760)]
    public int AgentOfflineHours { get; init; } = 24;

    [Range(1, 1000)]
    public decimal TokenSpikeMultiplier { get; init; } = 2.5m;

    [Range(1, long.MaxValue)]
    public long TokenSpikeMinTokens { get; init; } = 1_000_000;
}
