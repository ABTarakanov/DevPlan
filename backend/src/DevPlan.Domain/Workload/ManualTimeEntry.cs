namespace DevPlan.Domain.Workload;

/// <summary>
/// Категория ручной отметки. Категории «сессия с ИИ» нет намеренно: активность агента учитывается
/// автоматически, ручная отметка описывает только человеческую работу.
/// </summary>
public enum ManualTimeCategory
{
    Meetings,
    Review,
    ManualDevelopment,
    Acceptance,
    Administration,
    Other,
}

/// <summary>
/// Ручная отметка человеческих часов: дата, проект (и при необходимости стадия), минуты,
/// категория и комментарий. Отметку создаёт сам сотрудник или тимлид+; правка своих — в пределах
/// <see cref="EditWindowDays"/> дней.
/// </summary>
public sealed class ManualTimeEntry
{
    public const int NoteMaxLength = 500;

    public const int IdempotencyKeyMaxLength = 128;

    public const int MaxMinutesPerDay = 24 * 60;

    public const int EditWindowDays = 7;

    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid ProjectId { get; set; }

    public Guid? StageId { get; set; }

    public DateOnly WorkDate { get; set; }

    public int Minutes { get; set; }

    public ManualTimeCategory Category { get; set; }

    public string? Note { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Ключ идемпотентности создания; повторный запрос возвращает уже созданную отметку.</summary>
    public string? IdempotencyKey { get; set; }
}
