namespace DevPlan.Api.Ingest;

/// <summary>
/// Настройки harness из конфигурации сервера: интервалы, пороги пауз, лимиты батча и политика приватности.
/// Агент получает их через <c>/ingest/v1/config</c> и применяет к новым ходам; старые данные не пересчитываются.
/// </summary>
public sealed class HarnessOptions
{
    public const string SectionName = "Harness";

    public const int DefaultBatchMaxBytes = 1_048_576;

    public int HeartbeatIntervalSeconds { get; set; } = 60;

    public int SnapshotIntervalSeconds { get; set; } = 300;

    public int IdleGapSeconds { get; set; } = 300;

    public int BreakGapSeconds { get; set; } = 1800;

    public int BatchMaxEvents { get; set; } = 500;

    public int BatchMaxBytes { get; set; } = DefaultBatchMaxBytes;

    public string MinAgentVersion { get; set; } = "0.1.0";

    public bool SendCommitSubject { get; set; } = true;

    public bool SendCommitAuthor { get; set; } = true;

    public bool SendToolNames { get; set; }

    public TimeSpan EnrollmentCodeLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan AgentTokenLifetime { get; set; } = TimeSpan.FromDays(365);

    public TimeSpan OnlineWindow { get; set; } = TimeSpan.FromMinutes(5);

    public int EnrollmentCodeBytes { get; set; } = 24;

    public int AgentTokenBytes { get; set; } = 32;
}
