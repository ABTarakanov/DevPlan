namespace DevPlan.Domain.Projects;

/// <summary>Статус версии плана. Утверждённая и архивная версии не редактируются.</summary>
public enum StagePlanStatus
{
    Draft,
    Active,
    Archived,
}

/// <summary>База оценки токенов: все токены или только вход и выход.</summary>
public enum PlannedTokensBasis
{
    Total,
    Io,
}

/// <summary>Статус шага плана.</summary>
public enum StageStepStatus
{
    Planned,
    InProgress,
    Done,
    Cancelled,
}

/// <summary>
/// Версия плана стадии. Первая утверждённая версия — baseline; замена активного плана
/// создаёт новую версию и архивирует предыдущую, не изменяя её содержимое.
/// </summary>
public sealed class StagePlan
{
    public const int NoteMaxLength = 4000;
    public const int ChangeReasonMaxLength = 1000;
    public const int ArchiveReasonMaxLength = 1000;
    public const int IdempotencyKeyMaxLength = 128;
    public const int MaxSteps = 200;

    public Guid Id { get; set; }

    public Guid StageId { get; set; }

    public int Version { get; set; }

    public StagePlanStatus Status { get; set; } = StagePlanStatus.Draft;

    public DateOnly? DueDate { get; set; }

    public long? PlannedTokens { get; set; }

    public PlannedTokensBasis PlannedTokensBasis { get; set; } = PlannedTokensBasis.Total;

    public decimal? PlannedActiveHours { get; set; }

    public decimal? PlannedPeopleHours { get; set; }

    public int? PlannedCalendarDays { get; set; }

    public string? Note { get; set; }

    /// <summary>Причина замены активного плана; сохраняется у новой версии.</summary>
    public string? ChangeReason { get; set; }

    /// <summary>План, из которого скопирована версия.</summary>
    public Guid? SourcePlanId { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }

    public Guid? ArchivedBy { get; set; }

    public string? ArchiveReason { get; set; }

    /// <summary>Необязательный ключ идемпотентности ручного создания плана.</summary>
    public string? IdempotencyKey { get; set; }

    public List<StageStep> Steps { get; set; } = [];
}

/// <summary>Шаг плана: оценка, ответственный и текущий статус.</summary>
public sealed class StageStep
{
    public const int TitleMaxLength = 300;

    public Guid Id { get; set; }

    public Guid PlanId { get; set; }

    public int Seq { get; set; }

    public string Title { get; set; } = "";

    public long? EstimateTokens { get; set; }

    public decimal? EstimateHours { get; set; }

    public Guid? AssigneeId { get; set; }

    public StageStepStatus Status { get; set; } = StageStepStatus.Planned;

    public DateTimeOffset? CompletedAt { get; set; }

    public Guid? CompletedBy { get; set; }
}
