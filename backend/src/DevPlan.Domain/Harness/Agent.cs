namespace DevPlan.Domain.Harness;

/// <summary>Состояние агента: активен или отозван администратором.</summary>
public enum AgentStatus
{
    Active,
    Revoked,
}

/// <summary>
/// Устройство разработчика, с которого приходят метаданные. Агент привязан к пользователю и машине;
/// последняя связь обновляется heartbeat. Токен агента хранится отдельно и только в виде хеша.
/// </summary>
public sealed class Agent
{
    public const int MachineIdMaxLength = 128;
    public const int NameMaxLength = 200;
    public const int OsMaxLength = 128;
    public const int VersionMaxLength = 32;
    public const int TimeZoneMaxLength = 64;
    public const int StatusMaxLength = 32;

    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string MachineId { get; set; } = "";

    public string Name { get; set; } = "";

    public string Os { get; set; } = "";

    public string Version { get; set; } = "";

    public string TimeZone { get; set; } = "Europe/Moscow";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastSeenAt { get; set; }

    public DateTimeOffset? LastHeartbeatAt { get; set; }

    /// <summary>Последний статус из heartbeat: active, idle, paused, error.</summary>
    public string LastStatus { get; set; } = "active";

    public AgentStatus Status { get; set; } = AgentStatus.Active;

    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>Долговременный токен агента. На сервере хранится только хеш и префикс для интерфейса.</summary>
public sealed class AgentToken
{
    public const int PrefixMaxLength = 24;
    public const int HashMaxLength = 128;
    public const int ScopesMaxLength = 128;

    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public string TokenPrefix { get; set; } = "";

    public string TokenHash { get; set; } = "";

    public string Scopes { get; set; } = "ingest:write config:read";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Agent Agent { get; set; } = null!;
}

/// <summary>Одноразовый код регистрации устройства. Хранится только хеш; используется один раз и истекает.</summary>
public sealed class EnrollmentToken
{
    public const int HashMaxLength = 128;

    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public Guid? UsedByAgentId { get; set; }
}
