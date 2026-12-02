namespace DevPlan.Domain.Metrics;

/// <summary>Тип алерта: риск, просрочка, простой, офлайн агента или всплеск токенов.</summary>
public enum AlertType
{
    AtRisk,
    Overdue,
    Idle,
    AgentOffline,
    TokenSpike,
}

/// <summary>Важность алерта.</summary>
public enum AlertSeverity
{
    Info,
    Warning,
    Critical,
}

/// <summary>Состояние алерта: открыт, подтверждён, закрыт.</summary>
public enum AlertStatus
{
    Open,
    Acknowledged,
    Resolved,
}

/// <summary>Сущность, к которой относится алерт.</summary>
public static class AlertEntityTypes
{
    public const string Stage = "Stage";

    public const string Agent = "Agent";
}

/// <summary>
/// Алерт по стадии или агенту. Открытый алерт одного типа на сущность один: повторный расчёт обновляет
/// сообщение, а закрытие освобождает место для нового события.
/// </summary>
public sealed class Alert
{
    public const int MessageMaxLength = 2000;

    public const int EntityTypeMaxLength = 32;

    public Guid Id { get; set; }

    public Guid OrganizationId { get; set; }

    public AlertType Type { get; set; }

    public AlertSeverity Severity { get; set; }

    public string EntityType { get; set; } = "";

    public Guid EntityId { get; set; }

    public string Message { get; set; } = "";

    public AlertStatus Status { get; set; } = AlertStatus.Open;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public Guid? AcknowledgedBy { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public Guid? ResolvedBy { get; set; }
}
