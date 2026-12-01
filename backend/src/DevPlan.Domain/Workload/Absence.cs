namespace DevPlan.Domain.Workload;

/// <summary>Тип отсутствия. В MVP справочник фиксированный; настройка типов — в развитии настроек организации.</summary>
public enum AbsenceType
{
    Vacation,
    SickLeave,
    DayOff,
    Training,
    Other,
}

/// <summary>
/// Отсутствие сотрудника: период и вычитаемые минуты в день. <see cref="MinutesPerDay"/> = null
/// означает полный день — из ёмкости вычитается дневная ёмкость сотрудника.
/// </summary>
public sealed class Absence
{
    public const int NoteMaxLength = 500;

    public const int MaxDays = 365;

    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public DateOnly FromDate { get; set; }

    public DateOnly ToDate { get; set; }

    public AbsenceType Type { get; set; }

    /// <summary>Сколько минут в день вычитать; null — полный день (ёмкость сотрудника).</summary>
    public int? MinutesPerDay { get; set; }

    public string? Note { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
