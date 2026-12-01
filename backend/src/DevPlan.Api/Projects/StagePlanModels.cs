using System.ComponentModel.DataAnnotations;
using DevPlan.Domain.Projects;

namespace DevPlan.Api.Projects;

public sealed record StagePlanSummary(
    Guid Id,
    int Version,
    StagePlanStatus Status,
    DateOnly? DueDate,
    long? PlannedTokens,
    PlannedTokensBasis PlannedTokensBasis,
    decimal? PlannedActiveHours,
    decimal? PlannedPeopleHours,
    int? PlannedCalendarDays,
    bool IsBaseline,
    int TotalSteps,
    int CompletedSteps,
    decimal? ProgressPercent);

public sealed record StageStepDetail(
    Guid Id,
    Guid PlanId,
    int Seq,
    string Title,
    long? EstimateTokens,
    decimal? EstimateHours,
    Guid? AssigneeId,
    string? AssigneeName,
    StageStepStatus Status,
    DateTimeOffset? CompletedAt,
    Guid? CompletedBy,
    string? CompletedByName);

public sealed record StagePlanDetail(
    Guid Id,
    Guid StageId,
    int Version,
    StagePlanStatus Status,
    DateOnly? DueDate,
    long? PlannedTokens,
    PlannedTokensBasis PlannedTokensBasis,
    decimal? PlannedActiveHours,
    decimal? PlannedPeopleHours,
    int? PlannedCalendarDays,
    bool IsBaseline,
    int TotalSteps,
    int CompletedSteps,
    decimal? ProgressPercent,
    string? Note,
    string? ChangeReason,
    Guid? SourcePlanId,
    Guid? CreatedBy,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    Guid? ApprovedBy,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? ArchivedAt,
    string? ArchiveReason,
    IReadOnlyList<StageStepDetail> Steps);

/// <summary>Прогресс активных планов проекта; без планов процент равен null, а не нулю.</summary>
public sealed record PlanProgressSummary(
    int TotalStages,
    int StagesWithActivePlan,
    int TotalSteps,
    int CompletedSteps,
    decimal? ProgressPercent);

public sealed record StageStepInput
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(StageStep.TitleMaxLength)]
    public required string Title { get; init; }

    [Range(0, long.MaxValue)]
    public long? EstimateTokens { get; init; }

    [Range(0, 1_000_000)]
    public decimal? EstimateHours { get; init; }

    public Guid? AssigneeId { get; init; }
}

public sealed record CreateStagePlanRequest
{
    public DateOnly? DueDate { get; init; }

    [Range(0, long.MaxValue)]
    public long? PlannedTokens { get; init; }

    public PlannedTokensBasis PlannedTokensBasis { get; init; } = PlannedTokensBasis.Total;

    [Range(0, 1_000_000)]
    public decimal? PlannedActiveHours { get; init; }

    [Range(0, 1_000_000)]
    public decimal? PlannedPeopleHours { get; init; }

    [Range(1, 3650)]
    public int? PlannedCalendarDays { get; init; }

    [MaxLength(StagePlan.NoteMaxLength)]
    public string? Note { get; init; }

    /// <summary>Скопировать оценки и шаги из плана той же стадии или другой стадии того же проекта.</summary>
    public Guid? SourcePlanId { get; init; }

    [MaxLength(StagePlan.MaxSteps)]
    public IReadOnlyList<StageStepInput>? Steps { get; init; }
}

/// <summary>Полная замена содержимого черновика; активные и архивные версии неизменяемы.</summary>
public sealed record UpdateStagePlanRequest
{
    public DateOnly? DueDate { get; init; }

    [Range(0, long.MaxValue)]
    public long? PlannedTokens { get; init; }

    public PlannedTokensBasis PlannedTokensBasis { get; init; } = PlannedTokensBasis.Total;

    [Range(0, 1_000_000)]
    public decimal? PlannedActiveHours { get; init; }

    [Range(0, 1_000_000)]
    public decimal? PlannedPeopleHours { get; init; }

    [Range(1, 3650)]
    public int? PlannedCalendarDays { get; init; }

    [MaxLength(StagePlan.NoteMaxLength)]
    public string? Note { get; init; }

    [MaxLength(StagePlan.MaxSteps)]
    public IReadOnlyList<StageStepInput>? Steps { get; init; }
}

public sealed record ActivateStagePlanRequest
{
    [MaxLength(StagePlan.ChangeReasonMaxLength)]
    public string? Reason { get; init; }
}

public sealed record UpdateStageStepRequest
{
    public required StageStepStatus Status { get; init; }
}
