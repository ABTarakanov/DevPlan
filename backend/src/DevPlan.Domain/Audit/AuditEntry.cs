namespace DevPlan.Domain.Audit;

/// <summary>
/// Запись аудита: кто и что изменил, а также доступ к персональным метрикам и экспортам.
/// Значения <see cref="Before"/> и <see cref="After"/> — короткий JSON без персональных данных
/// сверх того, что и так видно в интерфейсе по роли.
/// </summary>
public sealed class AuditEntry
{
    public const int ActionMaxLength = 100;

    public const int EntityTypeMaxLength = 100;

    public const int EntityIdMaxLength = 200;

    public const int ActorNameMaxLength = 200;

    public const int IpMaxLength = 64;

    public Guid Id { get; set; }

    public Guid OrganizationId { get; set; }

    /// <summary>Кто выполнил действие; null — система (фоновая очистка).</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Имя на момент действия: пользователь мог быть переименован или удалён.</summary>
    public string? ActorName { get; set; }

    /// <summary>Машинное действие, например <c>report.employee.view</c>.</summary>
    public string Action { get; set; } = "";

    public string EntityType { get; set; } = "";

    public string? EntityId { get; set; }

    public string? Before { get; set; }

    public string? After { get; set; }

    public string? Ip { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Известные действия аудита: единые строки для фильтров, экспорта и тестов.</summary>
public static class AuditActions
{
    public const string ReportProjectView = "report.project.view";

    public const string ReportEmployeeView = "report.employee.view";

    public const string ReportAdoptionView = "report.adoption.view";

    public const string ReportExport = "report.export";

    public const string AuditView = "audit.view";

    public const string SettingsRetentionUpdate = "settings.retention.update";

    public const string SettingsForecastUpdate = "settings.forecast.update";

    public const string SettingsSecurityUpdate = "settings.security.update";

    public const string RetentionCleanup = "retention.cleanup";

    public const string AgentRevoke = "agent.revoke";
}
