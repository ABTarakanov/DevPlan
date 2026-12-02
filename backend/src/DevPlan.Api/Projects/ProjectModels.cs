using System.ComponentModel.DataAnnotations;
using DevPlan.Api.Metrics;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;

namespace DevPlan.Api.Projects;

public sealed record ProjectRepositoryItem(
    Guid Id,
    string Provider,
    string Url,
    string? DefaultBranch,
    string StagePattern,
    string FixPattern);

public sealed record ProjectMemberItem(
    Guid UserId,
    string UserName,
    string DisplayName,
    string Role);

public sealed record ProjectParticipant(
    Guid UserId,
    string UserName,
    string DisplayName);

/// <summary>Токены и ходы по одной модели: нужны для детализации стадии и проекта.</summary>
public sealed record ModelTokenUsage(
    string Model,
    int Sessions,
    int Turns,
    long TokensInput,
    long TokensOutput,
    long TokensCacheCreation,
    long TokensCacheRead,
    long TokensTotal);

public sealed record ProjectFacts(
    int ActiveStages,
    int TotalStages,
    int Participants,
    int Sessions,
    int Turns,
    long TokensTotal,
    double ActiveSeconds,
    int Commits,
    int UnmappedCount,
    DateTimeOffset? LastActivityAt);

public sealed record ProjectListItem(
    Guid Id,
    string Key,
    string Name,
    ProjectStatus Status,
    Guid? OwnerId,
    string? OwnerName,
    int ActiveStages,
    int TotalStages,
    int Participants,
    int UnmappedCount,
    DateTimeOffset? LastActivityAt,
    DateTimeOffset CreatedAt);

public sealed record ProjectDetail(
    Guid Id,
    string Key,
    string Name,
    string Description,
    ProjectStatus Status,
    Guid? OwnerId,
    string? OwnerName,
    DateOnly? StartDate,
    DateOnly? DueDate,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt,
    string? ArchiveReason,
    ProjectFacts Facts,
    IReadOnlyList<ModelTokenUsage> Models,
    IReadOnlyList<ProjectRepositoryItem> Repositories,
    IReadOnlyList<ProjectMemberItem> Members,
    IReadOnlyList<ProjectParticipant> Participants,
    IReadOnlyList<StageListItem> Stages,
    IReadOnlyList<CommitListItem> RecentCommits,
    PlanProgressSummary? PlanProgress);

public sealed record StageListItem(
    Guid Id,
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    string Key,
    int? Number,
    string Title,
    StageStatus Status,
    string? Branch,
    Guid? OwnerId,
    string? OwnerName,
    DateOnly? PlannedStart,
    DateOnly? PlannedEnd,
    DateTimeOffset? ActualStart,
    DateTimeOffset? ActualEnd,
    DateTimeOffset? ArchivedAt,
    string? ArchiveReason,
    int Turns,
    double ActiveSeconds,
    long TokensTotal,
    int Commits,
    DateTimeOffset? LastActivityAt,
    StagePlanSummary? ActivePlan,
    StagePlanSummary? LatestPlan);

public sealed record StageParticipant(
    Guid UserId,
    string UserName,
    string DisplayName);

public sealed record StageFacts(
    int Sessions,
    int Turns,
    double ActiveSeconds,
    double WaitSeconds,
    double BreakSeconds,
    long TokensInput,
    long TokensOutput,
    long TokensCacheCreation,
    long TokensCacheRead,
    long TokensTotal,
    int Commits,
    DateTimeOffset? LastActivityAt);

public sealed record StageHistoryItem(
    Guid Id,
    StageStatus? FromStatus,
    StageStatus ToStatus,
    Guid? ChangedBy,
    string? ChangedByName,
    DateTimeOffset ChangedAt,
    string Reason);

public sealed record StageDetail(
    Guid Id,
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    string Key,
    int? Number,
    string Title,
    StageStatus Status,
    string? Branch,
    Guid? OwnerId,
    string? OwnerName,
    DateOnly? PlannedStart,
    DateOnly? PlannedEnd,
    DateTimeOffset? ActualStart,
    DateTimeOffset? ActualEnd,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt,
    string? ArchiveReason,
    StageFacts Facts,
    IReadOnlyList<ModelTokenUsage> Models,
    IReadOnlyList<StageParticipant> Participants,
    IReadOnlyList<CommitListItem> Commits,
    IReadOnlyList<StageHistoryItem> History,
    StagePlanDetail? ActivePlan,
    StagePlanSummary? LatestPlan,
    bool CanUpdateSteps,
    PlanFactRow? PlanFact,
    IReadOnlyList<ForecastSnapshotItem> ForecastHistory);

public sealed record CommitListItem(
    Guid Id,
    Guid? ProjectId,
    Guid? StageId,
    string? StageKey,
    string Sha,
    string ShortSha,
    string? Branch,
    DateTimeOffset CommittedAt,
    string? AuthorEmail,
    string? Subject,
    int FilesChanged,
    int Insertions,
    int Deletions,
    Guid UserId,
    string UserName,
    string DisplayName);

public sealed record UnmappedItem(
    string RepositoryUrl,
    string Branch,
    Guid? ProjectId,
    string? ProjectKey,
    string? ProjectName,
    int Turns,
    long TokensTotal,
    double ActiveSeconds,
    IReadOnlyList<ProjectParticipant> Participants,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt);

public sealed record DeveloperListItem(
    Guid Id,
    string UserName,
    string DisplayName,
    UserRole Role,
    bool IsBlocked);

public sealed record ProjectRepositoryRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(ProjectRepository.UrlMaxLength)]
    public required string Url { get; init; }

    [MaxLength(ProjectRepository.DefaultBranchMaxLength)]
    public string? DefaultBranch { get; init; }

    [MaxLength(ProjectRepository.PatternMaxLength)]
    public string? StagePattern { get; init; }

    [MaxLength(ProjectRepository.PatternMaxLength)]
    public string? FixPattern { get; init; }
}

public sealed record CreateProjectRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(Project.KeyMaxLength)]
    [RegularExpression("^[a-z0-9][a-z0-9-]*$", ErrorMessage = "Ключ проекта: строчные латинские буквы, цифры и дефис.")]
    public required string Key { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(Project.NameMaxLength)]
    public required string Name { get; init; }

    [MaxLength(Project.DescriptionMaxLength)]
    public string? Description { get; init; }

    public Guid? OwnerId { get; init; }

    public DateOnly? StartDate { get; init; }

    public DateOnly? DueDate { get; init; }

    public IReadOnlyList<Guid>? MemberIds { get; init; }

    public IReadOnlyList<ProjectRepositoryRequest>? Repositories { get; init; }
}

public sealed record UpdateProjectRequest
{
    [MaxLength(Project.NameMaxLength)]
    public string? Name { get; init; }

    [MaxLength(Project.DescriptionMaxLength)]
    public string? Description { get; init; }

    public Guid? OwnerId { get; init; }

    /// <summary>Явно снять владельца: <c>OwnerId</c> = null недостаточно для PATCH.</summary>
    public bool ClearOwner { get; init; }

    public DateOnly? StartDate { get; init; }

    public DateOnly? DueDate { get; init; }

    public bool ClearDates { get; init; }

    /// <summary>Полный состав участников; null — не менять.</summary>
    public IReadOnlyList<Guid>? MemberIds { get; init; }
}

public sealed record ArchiveRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(Project.ArchiveReasonMaxLength)]
    public required string Reason { get; init; }
}

public sealed record UpdateRepositoryRequest
{
    [MaxLength(ProjectRepository.UrlMaxLength)]
    public string? Url { get; init; }

    [MaxLength(ProjectRepository.DefaultBranchMaxLength)]
    public string? DefaultBranch { get; init; }

    [MaxLength(ProjectRepository.PatternMaxLength)]
    public string? StagePattern { get; init; }

    [MaxLength(ProjectRepository.PatternMaxLength)]
    public string? FixPattern { get; init; }
}

public sealed record CreateStageRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(Stage.KeyMaxLength)]
    [RegularExpression("^[A-Za-z0-9][A-Za-z0-9._-]*$", ErrorMessage = "Ключ стадии: латинские буквы, цифры, точка, дефис и подчёркивание.")]
    public required string Key { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(Stage.TitleMaxLength)]
    public required string Title { get; init; }

    [MaxLength(Stage.BranchMaxLength)]
    public string? Branch { get; init; }

    public int? Number { get; init; }

    public Guid? OwnerId { get; init; }

    public DateOnly? PlannedStart { get; init; }

    public DateOnly? PlannedEnd { get; init; }
}

public sealed record UpdateStageRequest
{
    [MaxLength(Stage.TitleMaxLength)]
    public string? Title { get; init; }

    [MaxLength(Stage.BranchMaxLength)]
    public string? Branch { get; init; }

    public bool ClearBranch { get; init; }

    public int? Number { get; init; }

    public Guid? OwnerId { get; init; }

    public bool ClearOwner { get; init; }

    public DateOnly? PlannedStart { get; init; }

    public DateOnly? PlannedEnd { get; init; }

    public bool ClearDates { get; init; }
}

public sealed record ChangeStageStatusRequest
{
    public required StageStatus Status { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(StageStatusHistory.ReasonMaxLength)]
    public required string Reason { get; init; }
}

public sealed record LinkUnmappedRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(ProjectRepository.UrlMaxLength)]
    public required string RepositoryUrl { get; init; }

    [MaxLength(StageBranchMapping.BranchMaxLength)]
    public string? Branch { get; init; }

    public required Guid StageId { get; init; }
}

public sealed record CreateStageFromUnmappedRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(ProjectRepository.UrlMaxLength)]
    public required string RepositoryUrl { get; init; }

    [MaxLength(StageBranchMapping.BranchMaxLength)]
    public string? Branch { get; init; }

    public required Guid ProjectId { get; init; }

    [MaxLength(Stage.KeyMaxLength)]
    public string? Key { get; init; }

    [MaxLength(Stage.TitleMaxLength)]
    public string? Title { get; init; }
}

public sealed record IgnoreUnmappedRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(ProjectRepository.UrlMaxLength)]
    public required string RepositoryUrl { get; init; }

    [MaxLength(StageBranchMapping.BranchMaxLength)]
    public string? Branch { get; init; }
}
