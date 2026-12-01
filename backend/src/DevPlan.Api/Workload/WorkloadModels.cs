using System.ComponentModel.DataAnnotations;
using DevPlan.Domain.Users;
using DevPlan.Domain.Workload;

namespace DevPlan.Api.Workload;

/// <summary>Присутствие: heartbeat и отсутствия, не активность ИИ.</summary>
public enum WorkloadPresence
{
    Online,
    Idle,
    Offline,
    Absent,
}

/// <summary>Текущая (последняя) активность сотрудника: проект, стадия и время.</summary>
public sealed record WorkloadActivity(
    Guid? ProjectId,
    string? ProjectKey,
    string? ProjectName,
    Guid? StageId,
    string? StageKey,
    string? StageTitle,
    DateTimeOffset? LastActivityAt);

/// <summary>Один день сотрудника: ИИ-активность, ручные часы, ёмкость, отсутствие и загрузка.</summary>
public sealed record WorkloadDay(
    DateOnly Date,
    int ActiveMinutes,
    int ManualMinutes,
    int BusyMinutes,
    int CapacityMinutes,
    int AbsenceMinutes,
    int AvailableMinutes,
    decimal? LoadPercent,
    decimal? AiSharePercent,
    long TokensTotal,
    int Sessions,
    int Turns,
    int Commits,
    bool IsAbsent,
    AbsenceType? AbsenceKind);

/// <summary>Итоги за период. Ёмкость уже уменьшена на отсутствия.</summary>
public sealed record WorkloadTotals(
    DateOnly From,
    DateOnly To,
    int ActiveMinutes,
    int ManualMinutes,
    int BusyMinutes,
    int CapacityMinutes,
    int AbsenceMinutes,
    int AvailableMinutes,
    decimal? LoadPercent,
    decimal? AiSharePercent,
    long TokensTotal,
    int Sessions,
    int Turns,
    int Commits,
    int AbsentDays);

/// <summary>Строка экрана команды: присутствие, текущая стадия, сегодняшняя загрузка и итоги периода.</summary>
public sealed record WorkloadMember(
    Guid UserId,
    string UserName,
    string DisplayName,
    UserRole Role,
    string TimeZone,
    int CapacityMinutesPerDay,
    WorkloadPresence Presence,
    WorkloadActivity? Current,
    DateTimeOffset? LastActivityAt,
    DateTimeOffset? AgentLastSeenAt,
    WorkloadDay Today,
    WorkloadTotals Totals,
    IReadOnlyList<WorkloadDay> Days);

public sealed record WorkloadTeamResponse(
    DateOnly From,
    DateOnly To,
    DateTimeOffset GeneratedAt,
    Guid? ProjectId,
    IReadOnlyList<WorkloadMember> Members);

public sealed record ManualTimeEntryItem(
    Guid Id,
    Guid UserId,
    string UserName,
    string DisplayName,
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    Guid? StageId,
    string? StageKey,
    string? StageTitle,
    DateOnly WorkDate,
    int Minutes,
    ManualTimeCategory Category,
    string? Note,
    bool CanEdit,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AbsenceItem(
    Guid Id,
    Guid UserId,
    string UserName,
    string DisplayName,
    DateOnly FromDate,
    DateOnly ToDate,
    AbsenceType Type,
    int? MinutesPerDay,
    string? Note,
    bool CanEdit,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record WorkloadSessionItem(
    Guid Id,
    Guid? ProjectId,
    string? ProjectKey,
    string? ProjectName,
    Guid? StageId,
    string? StageKey,
    string? StageTitle,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    int ActiveMinutes,
    long TokensTotal,
    bool IsFinal);

public sealed record WorkloadStageItem(
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    Guid StageId,
    string StageKey,
    string StageTitle,
    DateTimeOffset FirstActivityAt,
    DateTimeOffset LastActivityAt,
    int ActiveMinutes,
    long TokensTotal,
    int Turns);

public sealed record DeveloperWorkloadResponse(
    Guid UserId,
    string UserName,
    string DisplayName,
    UserRole Role,
    string TimeZone,
    int CapacityMinutesPerDay,
    WorkloadPresence Presence,
    WorkloadActivity? Current,
    DateTimeOffset? LastActivityAt,
    DateTimeOffset? AgentLastSeenAt,
    DateOnly From,
    DateOnly To,
    WorkloadDay Today,
    WorkloadTotals Totals,
    IReadOnlyList<WorkloadDay> Days,
    IReadOnlyList<ManualTimeEntryItem> ManualEntries,
    IReadOnlyList<AbsenceItem> Absences,
    IReadOnlyList<WorkloadSessionItem> RecentSessions,
    IReadOnlyList<WorkloadStageItem> Stages,
    bool CanEditManualTime,
    bool CanEditAbsences);

public sealed record CreateManualTimeRequest
{
    /// <summary>Сотрудник; не задан — текущий пользователь. Другого сотрудника может указать тимлид+.</summary>
    public Guid? UserId { get; init; }

    public DateOnly WorkDate { get; init; }

    public Guid ProjectId { get; init; }

    public Guid? StageId { get; init; }

    [Range(1, ManualTimeEntry.MaxMinutesPerDay)]
    public int Minutes { get; init; }

    public ManualTimeCategory Category { get; init; }

    [MaxLength(ManualTimeEntry.NoteMaxLength)]
    public string? Note { get; init; }
}

/// <summary>Частичное изменение отметки; отсутствующие поля остаются как были.</summary>
public sealed record UpdateManualTimeRequest
{
    public DateOnly? WorkDate { get; init; }

    public Guid? ProjectId { get; init; }

    public Guid? StageId { get; init; }

    public bool ClearStage { get; init; }

    [Range(1, ManualTimeEntry.MaxMinutesPerDay)]
    public int? Minutes { get; init; }

    public ManualTimeCategory? Category { get; init; }

    [MaxLength(ManualTimeEntry.NoteMaxLength)]
    public string? Note { get; init; }

    public bool ClearNote { get; init; }
}

public sealed record CreateAbsenceRequest
{
    /// <summary>Сотрудник; не задан — текущий пользователь. Другого сотрудника может указать тимлид+.</summary>
    public Guid? UserId { get; init; }

    public DateOnly FromDate { get; init; }

    public DateOnly ToDate { get; init; }

    public AbsenceType Type { get; init; }

    /// <summary>Минуты в день; null — полный день (ёмкость сотрудника).</summary>
    [Range(1, ManualTimeEntry.MaxMinutesPerDay)]
    public int? MinutesPerDay { get; init; }

    [MaxLength(Absence.NoteMaxLength)]
    public string? Note { get; init; }
}

/// <summary>Частичное изменение отсутствия; отсутствующие поля остаются как были.</summary>
public sealed record UpdateAbsenceRequest
{
    public DateOnly? FromDate { get; init; }

    public DateOnly? ToDate { get; init; }

    public AbsenceType? Type { get; init; }

    [Range(1, ManualTimeEntry.MaxMinutesPerDay)]
    public int? MinutesPerDay { get; init; }

    public bool ClearMinutes { get; init; }

    [MaxLength(Absence.NoteMaxLength)]
    public string? Note { get; init; }

    public bool ClearNote { get; init; }
}
