using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevPlan.Agent;

/// <summary>Модели ingestion API и сериализация по snake_case-контракту.</summary>
public static class IngestJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public sealed record EnrollmentRequest(
    [property: JsonPropertyName("enrollment_token")] string EnrollmentToken,
    [property: JsonPropertyName("machine_id")] string MachineId,
    [property: JsonPropertyName("machine_name")] string MachineName,
    [property: JsonPropertyName("os")] string Os,
    [property: JsonPropertyName("agent_version")] string AgentVersion,
    [property: JsonPropertyName("timezone")] string Timezone);

public sealed record EnrollmentResponse(
    [property: JsonPropertyName("agent_id")] Guid AgentId,
    [property: JsonPropertyName("agent_token")] string AgentToken,
    [property: JsonPropertyName("token_expires_at")] DateTimeOffset TokenExpiresAt,
    [property: JsonPropertyName("config")] AgentConfigResponse Config);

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

public sealed record AgentProjectResponse(
    [property: JsonPropertyName("project_key")] string ProjectKey,
    [property: JsonPropertyName("repository_url")] string RepositoryUrl,
    [property: JsonPropertyName("stage_pattern")] string StagePattern,
    [property: JsonPropertyName("fix_pattern")] string FixPattern);

public sealed class BatchRequest
{
    [JsonPropertyName("schema_version")]
    public string SchemaVersion { get; init; } = "1.0";

    [JsonPropertyName("batch_id")]
    public string BatchId { get; init; } = "";

    [JsonPropertyName("agent_id")]
    public Guid AgentId { get; init; }

    [JsonPropertyName("sent_at")]
    public DateTimeOffset SentAt { get; init; }

    [JsonPropertyName("events")]
    public List<EventEnvelope> Events { get; init; } = [];
}

public sealed class EventEnvelope
{
    [JsonPropertyName("event_id")]
    public string EventId { get; init; } = "";

    [JsonPropertyName("type")]
    public string Type { get; init; } = "";

    [JsonPropertyName("occurred_at")]
    public DateTimeOffset OccurredAt { get; init; }

    [JsonPropertyName("payload")]
    public object? Payload { get; init; }
}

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

public sealed record HeartbeatPayload(
    [property: JsonPropertyName("agent_version")] string AgentVersion,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("current_project_key")] string? CurrentProjectKey,
    [property: JsonPropertyName("current_branch")] string? CurrentBranch,
    [property: JsonPropertyName("current_session_id")] string? CurrentSessionId,
    [property: JsonPropertyName("queue_size")] int QueueSize,
    [property: JsonPropertyName("last_event_at")] DateTimeOffset? LastEventAt,
    [property: JsonPropertyName("clock_skew_ms")] long ClockSkewMs);

public sealed record SessionSnapshot(
    [property: JsonPropertyName("session_id")] string SessionId,
    [property: JsonPropertyName("external_session_id")] string ExternalSessionId,
    [property: JsonPropertyName("project_key")] string ProjectKey,
    [property: JsonPropertyName("repository_url")] string RepositoryUrl,
    [property: JsonPropertyName("started_at")] DateTimeOffset StartedAt,
    [property: JsonPropertyName("ended_at")] DateTimeOffset EndedAt,
    [property: JsonPropertyName("timezone")] string Timezone,
    [property: JsonPropertyName("revision")] int Revision,
    [property: JsonPropertyName("is_final")] bool IsFinal,
    [property: JsonPropertyName("agent_version")] string AgentVersion,
    [property: JsonPropertyName("totals")] SessionTotals Totals,
    [property: JsonPropertyName("models")] IReadOnlyList<ModelUsage> Models,
    [property: JsonPropertyName("branch_tokens")] IReadOnlyList<SessionBranchToken> BranchTokens,
    [property: JsonPropertyName("turns")] IReadOnlyList<TurnSnapshot> Turns);

public sealed record SessionTotals(
    [property: JsonPropertyName("turns")] int Turns,
    [property: JsonPropertyName("active_seconds")] double ActiveSeconds,
    [property: JsonPropertyName("wait_seconds")] double WaitSeconds,
    [property: JsonPropertyName("break_seconds")] double BreakSeconds,
    [property: JsonPropertyName("tokens")] TokenTotals Tokens,
    [property: JsonPropertyName("subagent_tokens")] TokenTotals SubagentTokens);

public sealed record TokenTotals(
    [property: JsonPropertyName("input")] long Input,
    [property: JsonPropertyName("output")] long Output,
    [property: JsonPropertyName("cache_creation")] long CacheCreation,
    [property: JsonPropertyName("cache_read")] long CacheRead)
{
    public static TokenTotals Zero { get; } = new(0, 0, 0, 0);

    public TokenTotals Add(TokenTotals other) =>
        new(Input + other.Input, Output + other.Output, CacheCreation + other.CacheCreation, CacheRead + other.CacheRead);

    public long Total => Input + Output + CacheCreation + CacheRead;
}

public sealed record ModelUsage(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("turns")] int Turns,
    [property: JsonPropertyName("tokens")] TokenTotals Tokens);

public sealed record TurnSnapshot(
    [property: JsonPropertyName("turn_id")] string TurnId,
    [property: JsonPropertyName("seq")] int Seq,
    [property: JsonPropertyName("started_at")] DateTimeOffset StartedAt,
    [property: JsonPropertyName("ended_at")] DateTimeOffset EndedAt,
    [property: JsonPropertyName("branch")] string? Branch,
    [property: JsonPropertyName("stage_key")] string? StageKey,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("is_subagent")] bool IsSubagent,
    [property: JsonPropertyName("active_seconds")] double ActiveSeconds,
    [property: JsonPropertyName("wait_seconds")] double WaitSeconds,
    [property: JsonPropertyName("break_seconds")] double BreakSeconds,
    [property: JsonPropertyName("wait_before_seconds")] double WaitBeforeSeconds,
    [property: JsonPropertyName("break_before_seconds")] double BreakBeforeSeconds,
    [property: JsonPropertyName("tokens")] TokenTotals Tokens,
    [property: JsonPropertyName("tool_calls")] int ToolCalls,
    [property: JsonPropertyName("tool_names")] IReadOnlyList<string>? ToolNames);

public sealed record CommitPayload(
    [property: JsonPropertyName("sha")] string Sha,
    [property: JsonPropertyName("short_sha")] string ShortSha,
    [property: JsonPropertyName("project_key")] string ProjectKey,
    [property: JsonPropertyName("repository_url")] string RepositoryUrl,
    [property: JsonPropertyName("branch")] string? Branch,
    [property: JsonPropertyName("committed_at")] DateTimeOffset CommittedAt,
    [property: JsonPropertyName("author_email")] string? AuthorEmail,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("files_changed")] int FilesChanged,
    [property: JsonPropertyName("insertions")] int Insertions,
    [property: JsonPropertyName("deletions")] int Deletions);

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

public sealed record UsageTotals(
    [property: JsonPropertyName("sessions")] int Sessions,
    [property: JsonPropertyName("turns")] int Turns,
    [property: JsonPropertyName("active_seconds")] double ActiveSeconds,
    [property: JsonPropertyName("tokens")] TokenTotals Tokens);

public sealed record UsageReconciledPayload(
    [property: JsonPropertyName("date")] DateOnly Date,
    [property: JsonPropertyName("project_key")] string ProjectKey,
    [property: JsonPropertyName("branch")] string? Branch,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("totals")] UsageTotals Totals);
