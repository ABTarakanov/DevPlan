namespace DevPlan.Domain.Harness;

/// <summary>
/// Сессия Claude Code, собранная агентом. Ревизия растёт с каждым новым снимком; сервер хранит максимальную.
/// Итоги дублируют сумму ходов и нужны для быстрых ответов без чтения всех ходов.
/// </summary>
public sealed class WorkSession
{
    public const int ExternalIdMaxLength = 128;
    public const int ProjectKeyMaxLength = 64;
    public const int RepositoryUrlMaxLength = 512;
    public const int TimeZoneMaxLength = 64;
    public const int HashMaxLength = 64;

    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Проект, к которому отнесён репозиторий сессии; null — проект не найден.</summary>
    public Guid? ProjectId { get; set; }

    public string ExternalSessionId { get; set; } = "";

    public string ProjectKey { get; set; } = "";

    public string RepositoryUrl { get; set; } = "";

    /// <summary>Нормализованный URL репозитория для сопоставления без `.git` и хвостового `/`.</summary>
    public string RepositoryKey { get; set; } = "";

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset EndedAt { get; set; }

    public string TimeZone { get; set; } = "Europe/Moscow";

    public string AgentVersion { get; set; } = "";

    public string? ModelsJson { get; set; }

    public bool IsFinal { get; set; }

    public int Revision { get; set; }

    public int TurnCount { get; set; }

    public double ActiveSeconds { get; set; }

    public double WaitSeconds { get; set; }

    public double BreakSeconds { get; set; }

    public long TokensInput { get; set; }

    public long TokensOutput { get; set; }

    public long TokensCacheCreation { get; set; }

    public long TokensCacheRead { get; set; }

    public long SubagentTokensInput { get; set; }

    public long SubagentTokensOutput { get; set; }

    public long SubagentTokensCacheCreation { get; set; }

    public long SubagentTokensCacheRead { get; set; }

    /// <summary>Хеш содержимого принятого снимка: одна ревизия с другим содержимым — конфликт.</summary>
    public string PayloadHash { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<WorkTurn> Turns { get; set; } = [];

    public List<WorkSessionBranchToken> BranchTokens { get; set; } = [];
}

/// <summary>Токены сессии в разрезе ветки: нужны для сверки по ветке без потери точности.</summary>
public sealed class WorkSessionBranchToken
{
    public const int BranchMaxLength = 256;

    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    public string Branch { get; set; } = "";

    public long TokensInput { get; set; }

    public long TokensOutput { get; set; }

    public long TokensCacheCreation { get; set; }

    public long TokensCacheRead { get; set; }

    public long SubagentTokensInput { get; set; }

    public long SubagentTokensOutput { get; set; }

    public long SubagentTokensCacheCreation { get; set; }

    public long SubagentTokensCacheRead { get; set; }
}

/// <summary>Ход внутри сессии: от человеческого промпта до последнего действия Claude перед следующим промптом.</summary>
public sealed class WorkTurn
{
    public const int TurnIdMaxLength = 128;
    public const int BranchMaxLength = 256;
    public const int StageKeyMaxLength = 64;
    public const int ModelMaxLength = 128;
    public const int ToolNamesMaxLength = 2048;

    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    /// <summary>Проект хода; дублируется из сессии, чтобы выборки по проекту не джойнили сессии.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>Стадия, распознанная по ветке; null — unmapped или ветка проигнорирована.</summary>
    public Guid? StageId { get; set; }

    public string TurnId { get; set; } = "";

    public int Seq { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset EndedAt { get; set; }

    public string? Branch { get; set; }

    public string? StageKey { get; set; }

    public string Model { get; set; } = "";

    public bool IsSubagent { get; set; }

    public double ActiveSeconds { get; set; }

    public double WaitSeconds { get; set; }

    public double BreakSeconds { get; set; }

    public double WaitBeforeSeconds { get; set; }

    public double BreakBeforeSeconds { get; set; }

    public long TokensInput { get; set; }

    public long TokensOutput { get; set; }

    public long TokensCacheCreation { get; set; }

    public long TokensCacheRead { get; set; }

    public int ToolCalls { get; set; }

    /// <summary>JSON-массив имён инструментов, только если политика приватности разрешает.</summary>
    public string? ToolNamesJson { get; set; }
}

/// <summary>Коммит, найденный агентом в локальном репозитории. Тело, diff и список файлов не передаются.</summary>
public sealed class Commit
{
    public const int ProjectKeyMaxLength = 64;
    public const int RepositoryUrlMaxLength = 512;
    public const int ShaMaxLength = 64;
    public const int BranchMaxLength = 256;
    public const int AuthorMaxLength = 256;
    public const int SubjectMaxLength = 500;

    public Guid Id { get; set; }

    public Guid AgentId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Проект, к которому отнесён коммит; null — репозиторий ещё не привязан.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>Стадия, распознанная по ветке коммита.</summary>
    public Guid? StageId { get; set; }

    public string ProjectKey { get; set; } = "";

    public string RepositoryUrl { get; set; } = "";

    public string RepositoryKey { get; set; } = "";

    public string Sha { get; set; } = "";

    public string? Branch { get; set; }

    public DateTimeOffset CommittedAt { get; set; }

    public string? AuthorEmail { get; set; }

    public string? Subject { get; set; }

    public int FilesChanged { get; set; }

    public int Insertions { get; set; }

    public int Deletions { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}
