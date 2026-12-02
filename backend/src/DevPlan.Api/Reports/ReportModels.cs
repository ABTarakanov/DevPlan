using DevPlan.Api.Metrics;
using DevPlan.Domain.Projects;

namespace DevPlan.Api.Reports;

/// <summary>Карточка проекта в отчёте.</summary>
public sealed record ProjectReportProject(
    Guid Id,
    string Key,
    string Name,
    ProjectStatus Status,
    Guid? OwnerId,
    string? OwnerName,
    DateOnly? StartDate,
    DateOnly? DueDate,
    DateTimeOffset CreatedAt);

/// <summary>Итоги отчёта по проекту.</summary>
public sealed record ProjectReportSummary(
    int Stages,
    int ClosedStages,
    int Participants,
    long PlannedTokens,
    long ActualTokens,
    decimal? TokensPercent,
    decimal PlannedActiveHours,
    decimal ActualActiveHours,
    decimal PlannedPeopleHours,
    decimal ActualPeopleHours,
    int Commits);

/// <summary>Участник проекта и его вклад в проектные стадии.</summary>
public sealed record ProjectParticipantRow(
    Guid UserId,
    string DisplayName,
    string? Role,
    long Tokens,
    decimal ActiveHours,
    int ManualMinutes,
    decimal PeopleHours,
    int Sessions,
    int Turns,
    int Commits,
    DateTimeOffset? LastActivityAt);

/// <summary>Строка для отчёта в стиле Redmine.</summary>
public sealed record RedmineLine(string Key, string Title, string Text);

/// <summary>Ответ отчёта по проекту: стадии с планом / фактом, участники и строка Redmine.</summary>
public sealed record ProjectReportResponse(
    DateTimeOffset GeneratedAt,
    ProjectReportProject Project,
    ProjectReportSummary Summary,
    IReadOnlyList<PlanFactRow> Stages,
    IReadOnlyList<ProjectParticipantRow> Participants,
    IReadOnlyList<RedmineLine> RedmineLines);

/// <summary>Сотрудник в отчёте.</summary>
public sealed record EmployeeReportUser(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Role,
    string TimeZone,
    int CapacityMinutesPerDay);

/// <summary>Итоги отчёта по сотруднику за период.</summary>
public sealed record EmployeeReportTotals(
    long TokensTotal,
    long TokensInput,
    long TokensOutput,
    long TokensCacheCreation,
    long TokensCacheRead,
    decimal ActiveHours,
    int ManualMinutes,
    decimal PeopleHours,
    int Sessions,
    int Turns,
    int Commits,
    int ActiveDays);

/// <summary>День сотрудника: активность, токены, ручные отметки и коммиты.</summary>
public sealed record EmployeeReportDay(
    DateOnly Date,
    long TokensTotal,
    decimal ActiveHours,
    int ManualMinutes,
    decimal PeopleHours,
    int Sessions,
    int Turns,
    int Commits);

/// <summary>Разрез активности сотрудника по проекту и стадии.</summary>
public sealed record EmployeeReportStage(
    Guid? ProjectId,
    string? ProjectKey,
    string? ProjectName,
    Guid? StageId,
    string? StageKey,
    string? StageTitle,
    long TokensTotal,
    decimal ActiveHours,
    int ManualMinutes,
    decimal PeopleHours,
    int Sessions,
    int Turns,
    int Commits);

/// <summary>Ответ отчёта по сотруднику.</summary>
public sealed record EmployeeReportResponse(
    DateTimeOffset GeneratedAt,
    EmployeeReportUser User,
    DateOnly From,
    DateOnly To,
    EmployeeReportTotals Totals,
    IReadOnlyList<EmployeeReportDay> Days,
    IReadOnlyList<EmployeeReportStage> Stages,
    RedmineLine RedmineLine);

/// <summary>Доля стадий с активностью ИИ и расход токенов (P1).</summary>
public sealed record AdoptionProjectRow(
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    int Stages,
    int StagesWithAi,
    long Tokens,
    decimal ActiveHours,
    int Sessions);

public sealed record AdoptionReportResponse(
    DateTimeOffset GeneratedAt,
    DateOnly From,
    DateOnly To,
    int Stages,
    int StagesWithAi,
    decimal? StagesWithAiPercent,
    long Tokens,
    long? TokensPerAiStage,
    decimal ActiveHours,
    int Sessions,
    IReadOnlyList<AdoptionProjectRow> Projects);

/// <summary>Формат экспорта отчёта.</summary>
public enum ReportExportFormat
{
    Csv,
    Xlsx,
}

/// <summary>Тип экспортируемого отчёта.</summary>
public enum ReportExportKind
{
    Project,
    Employee,
}
