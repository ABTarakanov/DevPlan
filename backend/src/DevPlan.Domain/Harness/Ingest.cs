namespace DevPlan.Domain.Harness;

/// <summary>Принятый батч. Повтор с тем же batch_id в течение суток возвращает сохранённый результат.</summary>
public sealed class IngestBatch
{
    public const int BatchIdMaxLength = 64;
    public const int StatusMaxLength = 32;

    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public string BatchId { get; set; } = "";

    public DateTimeOffset ReceivedAt { get; set; }

    public int EventsCount { get; set; }

    public int AcceptedCount { get; set; }

    public int DuplicateCount { get; set; }

    public int RejectedCount { get; set; }

    public string Status { get; set; } = "accepted";

    /// <summary>Сохранённый ответ: повтор батча должен вернуть те же счётчики и отклонения.</summary>
    public string ResponseJson { get; set; } = "";
}

/// <summary>Событие батча — журнал идемпотентности по (agent_id, event_id).</summary>
public sealed class IngestEvent
{
    public const int EventIdMaxLength = 64;
    public const int TypeMaxLength = 64;
    public const int ErrorCodeMaxLength = 64;
    public const int ErrorMessageMaxLength = 1000;

    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public string EventId { get; set; } = "";

    public string Type { get; set; } = "";

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public string BatchId { get; set; } = "";

    public string Status { get; set; } = "accepted";

    public string? ErrorCode { get; set; }

    public string? ErrorMessage { get; set; }
}

/// <summary>Ошибка агента без содержимого промптов, кода и путей.</summary>
public sealed class AgentError
{
    public const int EventIdMaxLength = 64;
    public const int CodeMaxLength = 64;
    public const int MessageMaxLength = 2000;

    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public string EventId { get; set; } = "";

    public string Code { get; set; } = "";

    public string Message { get; set; } = "";

    public string? ContextJson { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}

/// <summary>Локальные итоги агента за день — для сверки с сервером, без автоматической правки.</summary>
public sealed class UsageReconciliation
{
    public const int ProjectKeyMaxLength = 64;
    public const int BranchMaxLength = 256;
    public const int SourceMaxLength = 32;

    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public DateOnly Date { get; set; }

    public string ProjectKey { get; set; } = "";

    public string? Branch { get; set; }

    public string Source { get; set; } = "devplan-agent";

    public int Sessions { get; set; }

    public int Turns { get; set; }

    public double ActiveSeconds { get; set; }

    public long TokensInput { get; set; }

    public long TokensOutput { get; set; }

    public long TokensCacheCreation { get; set; }

    public long TokensCacheRead { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}
