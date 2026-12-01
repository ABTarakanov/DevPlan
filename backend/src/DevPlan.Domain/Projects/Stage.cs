namespace DevPlan.Domain.Projects;

/// <summary>
/// Статус стадии. Переходы разрешены в любую сторону, но фиксируются в истории и требуют причины.
/// </summary>
public enum StageStatus
{
    NotStarted,
    Draft,
    InProgress,
    AwaitingAcceptance,
    AcceptanceIssues,
    Closed,
    PartiallyClosed,
    Cancelled,
}

/// <summary>
/// Стадия — единица работы в проекте: ключ, ветка, статус, ответственный, даты и активный план.
/// Факты (сессии, ходы, токены, коммиты) берутся из harness, план ведётся вручную.
/// </summary>
public sealed class Stage
{
    public const int KeyMaxLength = 64;
    public const int TitleMaxLength = 300;
    public const int BranchMaxLength = 256;
    public const int ArchiveReasonMaxLength = 1000;

    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public string Key { get; set; } = "";

    public int? Number { get; set; }

    public string Title { get; set; } = "";

    public StageStatus Status { get; set; } = StageStatus.NotStarted;

    public string? Branch { get; set; }

    public Guid? OwnerId { get; set; }

    public DateOnly? PlannedStart { get; set; }

    public DateOnly? PlannedEnd { get; set; }

    /// <summary>Активная версия плана; baseline хранится отдельно как первая утверждённая версия.</summary>
    public Guid? CurrentPlanId { get; set; }

    public DateTimeOffset? ActualStart { get; set; }

    public DateTimeOffset? ActualEnd { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }

    public Guid? ArchivedBy { get; set; }

    public string? ArchiveReason { get; set; }

    public Project? Project { get; set; }

    public List<StageStatusHistory> History { get; set; } = [];

    public List<StagePlan> Plans { get; set; } = [];
}

/// <summary>История смены статуса: кто, когда и почему. Первая запись — создание стадии.</summary>
public sealed class StageStatusHistory
{
    public const int ReasonMaxLength = 1000;

    public Guid Id { get; set; }

    public Guid StageId { get; set; }

    public StageStatus? FromStatus { get; set; }

    public StageStatus ToStatus { get; set; }

    public Guid? ChangedBy { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    public string Reason { get; set; } = "";
}

/// <summary>
/// Запомненное правило ветки: активность по паре (репозиторий, ветка) относить к стадии.
/// <see cref="StageId"/> = null — ветка игнорируется и не попадает в unmapped.
/// </summary>
public sealed class StageBranchMapping
{
    public const int BranchMaxLength = 256;

    public Guid Id { get; set; }

    public string RepositoryKey { get; set; } = "";

    public string Branch { get; set; } = "";

    public Guid? ProjectId { get; set; }

    public Guid? StageId { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
