using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using DevPlan.Domain.Harness;

namespace DevPlan.Api.Ingest;

/// <summary>Регистрация агента по одноразовому коду.</summary>
public sealed record EnrollmentRequest
{
    [Required(AllowEmptyStrings = false)]
    [JsonPropertyName("enrollment_token")]
    public required string EnrollmentToken { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(Agent.MachineIdMaxLength)]
    [JsonPropertyName("machine_id")]
    public required string MachineId { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(Agent.NameMaxLength)]
    [JsonPropertyName("machine_name")]
    public required string MachineName { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(Agent.OsMaxLength)]
    [JsonPropertyName("os")]
    public required string Os { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(Agent.VersionMaxLength)]
    [JsonPropertyName("agent_version")]
    public required string AgentVersion { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(Agent.TimeZoneMaxLength)]
    [JsonPropertyName("timezone")]
    public required string Timezone { get; init; }
}

/// <summary>Ответ регистрации: токен показывается один раз.</summary>
public sealed record EnrollmentResponse(
    [property: JsonPropertyName("agent_id")] Guid AgentId,
    [property: JsonPropertyName("agent_token")] string AgentToken,
    [property: JsonPropertyName("token_expires_at")] DateTimeOffset TokenExpiresAt,
    [property: JsonPropertyName("config")] AgentConfigResponse Config);

/// <summary>Конфигурация агента с сервера.</summary>
public sealed record AgentConfigResponse(
    [property: JsonPropertyName("schema_version")] string SchemaVersion,
    [property: JsonPropertyName("agent_id")] Guid AgentId,
    [property: JsonPropertyName("heartbeat_interval_seconds")] int HeartbeatIntervalSeconds,
    [property: JsonPropertyName("snapshot_interval_seconds")] int SnapshotIntervalSeconds,
    [property: JsonPropertyName("idle_gap_seconds")] int IdleGapSeconds,
    [property: JsonPropertyName("break_gap_seconds")] int BreakGapSeconds,
    [property: JsonPropertyName("batch_max_events")] int BatchMaxEvents,
    [property: JsonPropertyName("batch_max_bytes")] int BatchMaxBytes,
    [property: JsonPropertyName("min_agent_version")] string MinAgentVersion,
    [property: JsonPropertyName("privacy")] PrivacyResponse Privacy,
    [property: JsonPropertyName("projects")] IReadOnlyList<AgentProjectResponse> Projects,
    [property: JsonPropertyName("server_time")] DateTimeOffset ServerTime);

public sealed record PrivacyResponse(
    [property: JsonPropertyName("send_commit_subject")] bool SendCommitSubject,
    [property: JsonPropertyName("send_commit_author")] bool SendCommitAuthor,
    [property: JsonPropertyName("send_tool_names")] bool SendToolNames);

/// <summary>Проект и шаблоны веток; на этапе 01 список пуст — проекты появятся на этапе 02.</summary>
public sealed record AgentProjectResponse(
    [property: JsonPropertyName("project_key")] string ProjectKey,
    [property: JsonPropertyName("repository_url")] string RepositoryUrl,
    [property: JsonPropertyName("stage_pattern")] string StagePattern,
    [property: JsonPropertyName("fix_pattern")] string FixPattern);

/// <summary>Батч событий.</summary>
public sealed record BatchRequest
{
    [JsonPropertyName("schema_version")]
    public required string SchemaVersion { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(IngestBatch.BatchIdMaxLength)]
    [JsonPropertyName("batch_id")]
    public required string BatchId { get; init; }

    [JsonPropertyName("agent_id")]
    public Guid AgentId { get; init; }

    [JsonPropertyName("sent_at")]
    public DateTimeOffset SentAt { get; init; }

    [JsonPropertyName("events")]
    public IReadOnlyList<EventEnvelope> Events { get; init; } = [];
}

/// <summary>Конверт события.</summary>
public sealed record EventEnvelope
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(IngestEvent.EventIdMaxLength)]
    [JsonPropertyName("event_id")]
    public required string EventId { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(IngestEvent.TypeMaxLength)]
    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("occurred_at")]
    public DateTimeOffset OccurredAt { get; init; }

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; init; }
}

/// <summary>Ответ на батч: 202 даже при частично отклонённых событиях.</summary>
public sealed record BatchResponse(
    [property: JsonPropertyName("batch_id")] string BatchId,
    [property: JsonPropertyName("received_at")] DateTimeOffset ReceivedAt,
    [property: JsonPropertyName("accepted")] int Accepted,
    [property: JsonPropertyName("duplicates")] int Duplicates,
    [property: JsonPropertyName("rejected")] IReadOnlyList<RejectedEvent> Rejected,
    [property: JsonPropertyName("server_time")] DateTimeOffset ServerTime);

public sealed record RejectedEvent(
    [property: JsonPropertyName("event_id")] string EventId,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

/// <summary>Heartbeat: статус присутствия и текущая активность.</summary>
public sealed record HeartbeatPayload
{
    [JsonPropertyName("agent_version")]
    public string? AgentVersion { get; init; }

    [JsonPropertyName("status")]
    public string? Status { get; init; }

    [JsonPropertyName("current_project_key")]
    public string? CurrentProjectKey { get; init; }

    [JsonPropertyName("current_branch")]
    public string? CurrentBranch { get; init; }

    [JsonPropertyName("current_session_id")]
    public string? CurrentSessionId { get; init; }

    [JsonPropertyName("queue_size")]
    public int QueueSize { get; init; }

    [JsonPropertyName("last_event_at")]
    public DateTimeOffset? LastEventAt { get; init; }

    [JsonPropertyName("clock_skew_ms")]
    public long ClockSkewMs { get; init; }
}

/// <summary>Снимок сессии Claude Code.</summary>
public sealed record SessionSnapshotPayload
{
    [JsonPropertyName("session_id")]
    public string? SessionId { get; init; }

    [JsonPropertyName("external_session_id")]
    public string? ExternalSessionId { get; init; }

    [JsonPropertyName("project_key")]
    public string? ProjectKey { get; init; }

    [JsonPropertyName("repository_url")]
    public string? RepositoryUrl { get; init; }

    [JsonPropertyName("started_at")]
    public DateTimeOffset StartedAt { get; init; }

    [JsonPropertyName("ended_at")]
    public DateTimeOffset EndedAt { get; init; }

    [JsonPropertyName("timezone")]
    public string? Timezone { get; init; }

    [JsonPropertyName("revision")]
    public int Revision { get; init; }

    [JsonPropertyName("is_final")]
    public bool IsFinal { get; init; }

    [JsonPropertyName("agent_version")]
    public string? AgentVersion { get; init; }

    [JsonPropertyName("totals")]
    public SessionTotals? Totals { get; init; }

    [JsonPropertyName("models")]
    public IReadOnlyList<ModelUsage> Models { get; init; } = [];

    /// <summary>Токены в разрезе веток; аддитивное поле для сверки по ветке.</summary>
    [JsonPropertyName("branch_tokens")]
    public IReadOnlyList<BranchTokenPayload> BranchTokens { get; init; } = [];

    [JsonPropertyName("turns")]
    public IReadOnlyList<TurnPayload> Turns { get; init; } = [];
}

public sealed record BranchTokenPayload(
    [property: JsonPropertyName("branch")] string? Branch,
    [property: JsonPropertyName("tokens")] TokenTotals? Tokens,
    [property: JsonPropertyName("subagent_tokens")] TokenTotals? SubagentTokens);

public sealed record SessionTotals
{
    [JsonPropertyName("turns")]
    public int Turns { get; init; }

    [JsonPropertyName("active_seconds")]
    public double ActiveSeconds { get; init; }

    [JsonPropertyName("wait_seconds")]
    public double WaitSeconds { get; init; }

    [JsonPropertyName("break_seconds")]
    public double BreakSeconds { get; init; }

    [JsonPropertyName("tokens")]
    public TokenTotals? Tokens { get; init; }

    [JsonPropertyName("subagent_tokens")]
    public TokenTotals? SubagentTokens { get; init; }
}

public sealed record TokenTotals
{
    [JsonPropertyName("input")]
    public long Input { get; init; }

    [JsonPropertyName("output")]
    public long Output { get; init; }

    [JsonPropertyName("cache_creation")]
    public long CacheCreation { get; init; }

    [JsonPropertyName("cache_read")]
    public long CacheRead { get; init; }
}

public sealed record ModelUsage(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("turns")] int Turns,
    [property: JsonPropertyName("tokens")] TokenTotals Tokens);

public sealed record TurnPayload
{
    [JsonPropertyName("turn_id")]
    public string? TurnId { get; init; }

    [JsonPropertyName("seq")]
    public int Seq { get; init; }

    [JsonPropertyName("started_at")]
    public DateTimeOffset StartedAt { get; init; }

    [JsonPropertyName("ended_at")]
    public DateTimeOffset EndedAt { get; init; }

    [JsonPropertyName("branch")]
    public string? Branch { get; init; }

    [JsonPropertyName("stage_key")]
    public string? StageKey { get; init; }

    [JsonPropertyName("model")]
    public string? Model { get; init; }

    [JsonPropertyName("is_subagent")]
    public bool IsSubagent { get; init; }

    [JsonPropertyName("active_seconds")]
    public double ActiveSeconds { get; init; }

    [JsonPropertyName("wait_seconds")]
    public double WaitSeconds { get; init; }

    [JsonPropertyName("break_seconds")]
    public double BreakSeconds { get; init; }

    [JsonPropertyName("wait_before_seconds")]
    public double WaitBeforeSeconds { get; init; }

    [JsonPropertyName("break_before_seconds")]
    public double BreakBeforeSeconds { get; init; }

    [JsonPropertyName("tokens")]
    public TokenTotals? Tokens { get; init; }

    [JsonPropertyName("tool_calls")]
    public int ToolCalls { get; init; }

    [JsonPropertyName("tool_names")]
    public IReadOnlyList<string>? ToolNames { get; init; }
}

public sealed record CommitPayload
{
    [JsonPropertyName("sha")]
    public string? Sha { get; init; }

    [JsonPropertyName("short_sha")]
    public string? ShortSha { get; init; }

    [JsonPropertyName("project_key")]
    public string? ProjectKey { get; init; }

    [JsonPropertyName("repository_url")]
    public string? RepositoryUrl { get; init; }

    [JsonPropertyName("branch")]
    public string? Branch { get; init; }

    [JsonPropertyName("committed_at")]
    public DateTimeOffset CommittedAt { get; init; }

    [JsonPropertyName("author_email")]
    public string? AuthorEmail { get; init; }

    [JsonPropertyName("subject")]
    public string? Subject { get; init; }

    [JsonPropertyName("files_changed")]
    public int FilesChanged { get; init; }

    [JsonPropertyName("insertions")]
    public int Insertions { get; init; }

    [JsonPropertyName("deletions")]
    public int Deletions { get; init; }
}

public sealed record AgentErrorPayload
{
    [JsonPropertyName("code")]
    public string? Code { get; init; }

    [JsonPropertyName("message")]
    public string? Message { get; init; }

    [JsonPropertyName("retryable")]
    public bool Retryable { get; init; }

    [JsonPropertyName("context")]
    public JsonElement? Context { get; init; }
}

public sealed record UsageReconciledPayload
{
    [JsonPropertyName("date")]
    public DateOnly Date { get; init; }

    [JsonPropertyName("project_key")]
    public string? ProjectKey { get; init; }

    [JsonPropertyName("branch")]
    public string? Branch { get; init; }

    [JsonPropertyName("source")]
    public string? Source { get; init; }

    [JsonPropertyName("totals")]
    public UsageTotals? Totals { get; init; }
}

public sealed record UsageTotals
{
    [JsonPropertyName("sessions")]
    public int Sessions { get; init; }

    [JsonPropertyName("turns")]
    public int Turns { get; init; }

    [JsonPropertyName("active_seconds")]
    public double ActiveSeconds { get; init; }

    [JsonPropertyName("tokens")]
    public TokenTotals? Tokens { get; init; }
}

/// <summary>Сверка локальных и серверных итогов по ветке и периоду.</summary>
public sealed record ReconciliationResponse(
    [property: JsonPropertyName("branch")] string Branch,
    [property: JsonPropertyName("from")] DateOnly From,
    [property: JsonPropertyName("to")] DateOnly To,
    [property: JsonPropertyName("sessions")] int Sessions,
    [property: JsonPropertyName("turns")] int Turns,
    [property: JsonPropertyName("active_seconds")] double ActiveSeconds,
    [property: JsonPropertyName("wait_seconds")] double WaitSeconds,
    [property: JsonPropertyName("break_seconds")] double BreakSeconds,
    [property: JsonPropertyName("tokens")] TokenTotals Tokens);

/// <summary>Запрос кода регистрации для администратора; без UserId — для себя.</summary>
public sealed record EnrollmentCodeRequest
{
    [JsonPropertyName("user_id")]
    public Guid? UserId { get; init; }
}

public sealed record EnrollmentCodeResponse(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("expires_at")] DateTimeOffset ExpiresAt);

/// <summary>Агент в списке рабочего места. Токен показывается только префиксом.</summary>
public sealed record AgentListItem(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("user_id")] Guid UserId,
    [property: JsonPropertyName("user_name")] string UserName,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("machine_name")] string MachineName,
    [property: JsonPropertyName("machine_id")] string MachineId,
    [property: JsonPropertyName("os")] string Os,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("last_seen_at")] DateTimeOffset? LastSeenAt,
    [property: JsonPropertyName("last_heartbeat_at")] DateTimeOffset? LastHeartbeatAt,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("token_prefix")] string? TokenPrefix);
