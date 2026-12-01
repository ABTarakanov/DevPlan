using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevPlan.Api.Projects;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Ingest;

/// <summary>
/// Обработка батча: идемпотентность по batch_id и event_id, проверка инвариантов, сохранение сессий,
/// ходов и коммитов. События обрабатываются в одной транзакции; отклонённые перечисляются в ответе.
/// </summary>
public sealed partial class IngestBatchService(
    DevPlanDbContext db,
    StageMappingService mapping,
    IOptions<HarnessOptions> options,
    TimeProvider clock,
    ILogger<IngestBatchService> logger)
{
    public const string SchemaVersion = "1.0";

    private static readonly HashSet<string> KnownTypes =
    [
        "agent.heartbeat",
        "session.snapshot",
        "commit.created",
        "stage.detected",
        "agent.error",
        "usage.reconciled",
    ];

    public async Task<BatchResponse> ProcessAsync(
        AuthenticatedAgent agent, BatchRequest request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.SchemaVersion, SchemaVersion, StringComparison.Ordinal))
        {
            throw new IngestRequestException(
                StatusCodes.Status422UnprocessableEntity, "SCHEMA_UNSUPPORTED", "Версия схемы не поддерживается.");
        }

        if (request.AgentId != Guid.Empty && request.AgentId != agent.Agent.Id)
        {
            throw new IngestRequestException(
                StatusCodes.Status403Forbidden, "FORBIDDEN", "agent_id не совпадает с токеном.");
        }

        if (!string.IsNullOrWhiteSpace(request.BatchId) && request.BatchId.Length > IngestBatch.BatchIdMaxLength)
        {
            throw new IngestRequestException(
                StatusCodes.Status422UnprocessableEntity, "VALIDATION", "batch_id слишком длинный.");
        }

        if (string.IsNullOrWhiteSpace(request.BatchId))
        {
            throw new IngestRequestException(
                StatusCodes.Status422UnprocessableEntity, "VALIDATION", "batch_id обязателен.");
        }

        if (request.Events.Count > options.Value.BatchMaxEvents)
        {
            throw new IngestRequestException(
                StatusCodes.Status413PayloadTooLarge,
                "PAYLOAD_TOO_LARGE",
                $"В батче больше {options.Value.BatchMaxEvents} событий.");
        }

        var existing = await db.IngestBatches.SingleOrDefaultAsync(
            b => b.AgentId == agent.Agent.Id && b.BatchId == request.BatchId, cancellationToken);
        if (existing is not null)
        {
            var cached = JsonSerializer.Deserialize<BatchResponse>(existing.ResponseJson, IngestProblems.JsonOptions);
            if (cached is not null)
            {
                return cached;
            }
        }

        var now = clock.GetUtcNow();
        var accepted = 0;
        var duplicates = 0;
        var rejected = new List<RejectedEvent>();
        var seenEventIds = new HashSet<string>(StringComparer.Ordinal);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        foreach (var envelope in request.Events)
        {
            if (string.IsNullOrWhiteSpace(envelope.EventId) || envelope.EventId.Length > IngestEvent.EventIdMaxLength)
            {
                rejected.Add(new RejectedEvent(envelope.EventId, "VALIDATION", "event_id пуст или слишком длинный."));
                continue;
            }

            if (!seenEventIds.Add(envelope.EventId))
            {
                duplicates++;
                continue;
            }

            var alreadyStored = await db.IngestEvents.AnyAsync(
                e => e.AgentId == agent.Agent.Id && e.EventId == envelope.EventId, cancellationToken);
            if (alreadyStored)
            {
                duplicates++;
                continue;
            }

            var outcome = await ProcessEventAsync(agent, envelope, now, cancellationToken);
            if (outcome.Kind == EventOutcomeKind.Accepted)
            {
                accepted++;
            }
            else if (outcome.Kind == EventOutcomeKind.Duplicate)
            {
                duplicates++;
            }
            else
            {
                rejected.Add(new RejectedEvent(envelope.EventId, outcome.Code!, outcome.Message!));
            }

            db.IngestEvents.Add(new IngestEvent
            {
                Id = Guid.CreateVersion7(now),
                AgentId = agent.Agent.Id,
                EventId = envelope.EventId,
                Type = envelope.Type,
                OccurredAt = envelope.OccurredAt.ToUniversalTime(),
                ReceivedAt = now,
                BatchId = request.BatchId,
                Status = outcome.Kind == EventOutcomeKind.Accepted ? "accepted"
                    : outcome.Kind == EventOutcomeKind.Duplicate ? "duplicate" : "rejected",
                ErrorCode = outcome.Code,
                ErrorMessage = outcome.Message,
            });
        }

        var response = new BatchResponse(
            request.BatchId, now, accepted, duplicates, rejected, now);
        db.IngestBatches.Add(new IngestBatch
        {
            Id = Guid.CreateVersion7(now),
            AgentId = agent.Agent.Id,
            BatchId = request.BatchId,
            ReceivedAt = now,
            EventsCount = request.Events.Count,
            AcceptedCount = accepted,
            DuplicateCount = duplicates,
            RejectedCount = rejected.Count,
            Status = rejected.Count == 0 ? "accepted" : "partial",
            ResponseJson = JsonSerializer.Serialize(response, IngestProblems.JsonOptions),
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            foreach (var entry in exception.Entries)
            {
                LogConcurrencyConflict(logger, entry.Metadata.ClrType.Name, entry.State.ToString());
            }

            throw;
        }

        await transaction.CommitAsync(cancellationToken);        LogBatchProcessed(logger, agent.Agent.Id, request.BatchId, accepted, duplicates, rejected.Count);
        return response;
    }

    private async Task<EventOutcome> ProcessEventAsync(
        AuthenticatedAgent agent, EventEnvelope envelope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (envelope.OccurredAt == default)
        {
            return Reject("VALIDATION", "occurred_at обязателен.");
        }

        return envelope.Type switch
        {
            "agent.heartbeat" => ProcessHeartbeat(agent, envelope, now),
            "session.snapshot" => await ProcessSnapshotAsync(agent, envelope, now, cancellationToken),
            "commit.created" => await ProcessCommitAsync(agent, envelope, now, cancellationToken),
            "stage.detected" => EventOutcome.Accepted(),
            "agent.error" => await ProcessAgentErrorAsync(agent, envelope, now),
            "usage.reconciled" => await ProcessUsageAsync(agent, envelope, now),
            _ when KnownTypes.Contains(envelope.Type) => Reject("VALIDATION", "Событие не может быть обработано."),
            _ => Reject("VALIDATION", "Неизвестный тип события."),
        };
    }

    private EventOutcome ProcessHeartbeat(AuthenticatedAgent agent, EventEnvelope envelope, DateTimeOffset now)
    {
        var payload = Deserialize<HeartbeatPayload>(envelope);
        if (payload is null)
        {
            return Reject("VALIDATION", "Тело heartbeat не прочитано.");
        }

        agent.Agent.LastSeenAt = now;
        agent.Agent.LastHeartbeatAt = now;
        agent.Agent.LastStatus = Truncate(payload.Status ?? "active", Agent.StatusMaxLength);
        if (!string.IsNullOrWhiteSpace(payload.AgentVersion))
        {
            agent.Agent.Version = Truncate(payload.AgentVersion, Agent.VersionMaxLength);
        }

        return EventOutcome.Accepted();
    }

    private async Task<EventOutcome> ProcessSnapshotAsync(
        AuthenticatedAgent agent, EventEnvelope envelope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var payload = Deserialize<SessionSnapshotPayload>(envelope);
        if (payload is null)
        {
            return Reject("VALIDATION", "Снимок сессии не прочитан.");
        }

        var validation = ValidateSnapshot(payload);
        if (validation is not null)
        {
            return Reject("VALIDATION", validation);
        }

        var sessionId = payload.SessionId!;        var existing = await db.WorkSessions
            .Include(s => s.Turns)
            .Include(s => s.BranchTokens)
            .SingleOrDefaultAsync(
                s => s.AgentId == agent.Agent.Id && s.ExternalSessionId == sessionId, cancellationToken);
        var hash = Hash(envelope.Payload.GetRawText());
        if (existing is not null)
        {
            if (payload.Revision < existing.Revision)
            {
                return EventOutcome.Duplicate();
            }

            if (payload.Revision == existing.Revision)
            {
                return string.Equals(existing.PayloadHash, hash, StringComparison.Ordinal)
                    ? EventOutcome.Duplicate()
                    : Reject("CONFLICT", "Ревизия снимка уже принята с другим содержимым.");
            }

            if (existing.IsFinal)
            {
                LogLateUpdate(logger, existing.Id, payload.Revision);
            }
        }

        var session = existing ?? new WorkSession
        {
            Id = Guid.CreateVersion7(now),
            AgentId = agent.Agent.Id,
            UserId = agent.User.Id,
            ExternalSessionId = sessionId,
            CreatedAt = now,
            Turns = [],
            BranchTokens = [],
        };
        session.ProjectKey = Truncate(payload.ProjectKey!, WorkSession.ProjectKeyMaxLength);
        session.RepositoryUrl = Truncate(payload.RepositoryUrl!, WorkSession.RepositoryUrlMaxLength);
        session.RepositoryKey = RepositoryUrls.Normalize(payload.RepositoryUrl!);
        session.StartedAt = payload.StartedAt.ToUniversalTime();
        session.EndedAt = payload.EndedAt.ToUniversalTime();
        session.TimeZone = Truncate(payload.Timezone!, WorkSession.TimeZoneMaxLength);
        session.AgentVersion = Truncate(payload.AgentVersion ?? agent.Agent.Version, Agent.VersionMaxLength);
        session.ModelsJson = payload.Models is { Count: > 0 }
            ? JsonSerializer.Serialize(payload.Models, IngestProblems.JsonOptions)
            : null;
        session.IsFinal = payload.IsFinal;
        session.Revision = payload.Revision;
        session.PayloadHash = hash;
        var totals = payload.Totals!;
        session.TurnCount = totals.Turns;
        session.ActiveSeconds = totals.ActiveSeconds;
        session.WaitSeconds = totals.WaitSeconds;
        session.BreakSeconds = totals.BreakSeconds;
        session.TokensInput = totals.Tokens?.Input ?? 0;
        session.TokensOutput = totals.Tokens?.Output ?? 0;
        session.TokensCacheCreation = totals.Tokens?.CacheCreation ?? 0;
        session.TokensCacheRead = totals.Tokens?.CacheRead ?? 0;
        session.SubagentTokensInput = totals.SubagentTokens?.Input ?? 0;
        session.SubagentTokensOutput = totals.SubagentTokens?.Output ?? 0;
        session.SubagentTokensCacheCreation = totals.SubagentTokens?.CacheCreation ?? 0;
        session.SubagentTokensCacheRead = totals.SubagentTokens?.CacheRead ?? 0;
        session.UpdatedAt = now;
        ApplyTurns(session, payload, now);
        ApplyBranchTokens(session, payload, now);
        await mapping.ApplySnapshotAsync(session, now, cancellationToken);

        if (existing is null)
        {
            db.WorkSessions.Add(session);
        }

        return EventOutcome.Accepted();
    }

    private void ApplyTurns(WorkSession session, SessionSnapshotPayload payload, DateTimeOffset now)
    {
        var existing = session.Turns.ToDictionary(t => t.TurnId, StringComparer.Ordinal);
        var incoming = new HashSet<string>(StringComparer.Ordinal);
        foreach (var turn in payload.Turns ?? [])
        {
            var turnId = Truncate(turn.TurnId!, WorkTurn.TurnIdMaxLength);
            incoming.Add(turnId);
            if (existing.TryGetValue(turnId, out var entity))
            {
                UpdateTurn(entity, turn);
            }
            else
            {
                var created = MapTurn(turn, session.Id, now);
                session.Turns.Add(created);
                db.WorkTurns.Add(created);
            }
        }

        foreach (var stale in session.Turns.Where(turn => !incoming.Contains(turn.TurnId)).ToList())
        {
            session.Turns.Remove(stale);
            db.WorkTurns.Remove(stale);
        }
    }

    private void ApplyBranchTokens(WorkSession session, SessionSnapshotPayload payload, DateTimeOffset now)
    {
        var existing = session.BranchTokens.ToDictionary(t => t.Branch, StringComparer.Ordinal);
        var incoming = new HashSet<string>(StringComparer.Ordinal);
        foreach (var branch in payload.BranchTokens ?? [])
        {
            var key = Truncate(branch.Branch ?? "(нет ветки)", WorkSessionBranchToken.BranchMaxLength);
            incoming.Add(key);
            if (existing.TryGetValue(key, out var entity))
            {
                UpdateBranchToken(entity, branch);
            }
            else
            {
                entity = new WorkSessionBranchToken
                {
                    Id = Guid.CreateVersion7(now),
                    SessionId = session.Id,
                    Branch = key,
                };
                UpdateBranchToken(entity, branch);
                session.BranchTokens.Add(entity);
                db.WorkSessionBranchTokens.Add(entity);
            }
        }

        foreach (var stale in session.BranchTokens.Where(t => !incoming.Contains(t.Branch)).ToList())
        {
            session.BranchTokens.Remove(stale);
            db.WorkSessionBranchTokens.Remove(stale);
        }
    }

    private static void UpdateBranchToken(WorkSessionBranchToken entity, BranchTokenPayload payload)
    {
        entity.TokensInput = payload.Tokens?.Input ?? 0;
        entity.TokensOutput = payload.Tokens?.Output ?? 0;
        entity.TokensCacheCreation = payload.Tokens?.CacheCreation ?? 0;
        entity.TokensCacheRead = payload.Tokens?.CacheRead ?? 0;
        entity.SubagentTokensInput = payload.SubagentTokens?.Input ?? 0;
        entity.SubagentTokensOutput = payload.SubagentTokens?.Output ?? 0;
        entity.SubagentTokensCacheCreation = payload.SubagentTokens?.CacheCreation ?? 0;
        entity.SubagentTokensCacheRead = payload.SubagentTokens?.CacheRead ?? 0;
    }

    private static WorkTurn MapTurn(TurnPayload turn, Guid sessionId, DateTimeOffset now)
    {
        var entity = new WorkTurn
        {
            Id = Guid.CreateVersion7(now),
            SessionId = sessionId,
        };
        UpdateTurn(entity, turn);
        return entity;
    }

    private static void UpdateTurn(WorkTurn entity, TurnPayload turn)
    {
        entity.TurnId = Truncate(turn.TurnId!, WorkTurn.TurnIdMaxLength);
        entity.Seq = turn.Seq;
        entity.StartedAt = turn.StartedAt.ToUniversalTime();
        entity.EndedAt = turn.EndedAt.ToUniversalTime();
        entity.Branch = TruncateNullable(turn.Branch, WorkTurn.BranchMaxLength);
        entity.StageKey = TruncateNullable(turn.StageKey, WorkTurn.StageKeyMaxLength);
        entity.Model = Truncate(turn.Model ?? "", WorkTurn.ModelMaxLength);
        entity.IsSubagent = turn.IsSubagent;
        entity.ActiveSeconds = turn.ActiveSeconds;
        entity.WaitSeconds = turn.WaitSeconds;
        entity.BreakSeconds = turn.BreakSeconds;
        entity.WaitBeforeSeconds = turn.WaitBeforeSeconds;
        entity.BreakBeforeSeconds = turn.BreakBeforeSeconds;
        entity.TokensInput = turn.Tokens?.Input ?? 0;
        entity.TokensOutput = turn.Tokens?.Output ?? 0;
        entity.TokensCacheCreation = turn.Tokens?.CacheCreation ?? 0;
        entity.TokensCacheRead = turn.Tokens?.CacheRead ?? 0;
        entity.ToolCalls = turn.ToolCalls;
        entity.ToolNamesJson = turn.ToolNames is { Count: > 0 }
            ? Truncate(JsonSerializer.Serialize(turn.ToolNames, IngestProblems.JsonOptions), WorkTurn.ToolNamesMaxLength)
            : null;
    }

    private async Task<EventOutcome> ProcessCommitAsync(
        AuthenticatedAgent agent, EventEnvelope envelope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var payload = Deserialize<CommitPayload>(envelope);
        if (payload is null)
        {
            return Reject("VALIDATION", "Коммит не прочитан.");
        }

        var validation = ValidateCommit(payload);
        if (validation is not null)
        {
            return Reject("VALIDATION", validation);
        }

        var projectKey = Truncate(payload.ProjectKey!, Commit.ProjectKeyMaxLength);
        var sha = Truncate(payload.Sha!, Commit.ShaMaxLength);
        var exists = await db.Commits.AnyAsync(
            c => c.ProjectKey == projectKey && c.Sha == sha, cancellationToken);
        if (exists)
        {
            return EventOutcome.Duplicate();
        }

        var resolution = await mapping.ResolveCommitAsync(
            payload.RepositoryUrl!, payload.ProjectKey!, payload.Branch, now, cancellationToken);
        db.Commits.Add(new Commit
        {
            Id = Guid.CreateVersion7(now),
            AgentId = agent.Agent.Id,
            UserId = agent.User.Id,
            ProjectId = resolution.ProjectId,
            StageId = resolution.StageId,
            ProjectKey = projectKey,
            RepositoryUrl = Truncate(payload.RepositoryUrl!, Commit.RepositoryUrlMaxLength),
            RepositoryKey = resolution.RepositoryKey,
            Sha = sha,
            Branch = TruncateNullable(payload.Branch, Commit.BranchMaxLength),
            CommittedAt = payload.CommittedAt.ToUniversalTime(),
            AuthorEmail = options.Value.SendCommitAuthor
                ? TruncateNullable(payload.AuthorEmail, Commit.AuthorMaxLength)
                : null,
            Subject = options.Value.SendCommitSubject
                ? TruncateNullable(payload.Subject, Commit.SubjectMaxLength)
                : null,
            FilesChanged = payload.FilesChanged,
            Insertions = payload.Insertions,
            Deletions = payload.Deletions,
            ReceivedAt = now,
        });
        return EventOutcome.Accepted();
    }

    private Task<EventOutcome> ProcessAgentErrorAsync(
        AuthenticatedAgent agent, EventEnvelope envelope, DateTimeOffset now)
    {
        var payload = Deserialize<AgentErrorPayload>(envelope);
        if (payload is null || string.IsNullOrWhiteSpace(payload.Code) || string.IsNullOrWhiteSpace(payload.Message))
        {
            return Task.FromResult(Reject("VALIDATION", "agent.error требует code и message."));
        }

        db.AgentErrors.Add(new AgentError
        {
            Id = Guid.CreateVersion7(now),
            AgentId = agent.Agent.Id,
            EventId = envelope.EventId,
            Code = Truncate(payload.Code, AgentError.CodeMaxLength),
            Message = Truncate(payload.Message, AgentError.MessageMaxLength),
            ContextJson = payload.Context is { ValueKind: not JsonValueKind.Null } context
                ? Truncate(context.GetRawText(), 4000)
                : null,
            OccurredAt = envelope.OccurredAt.ToUniversalTime(),
            ReceivedAt = now,
        });
        return Task.FromResult(EventOutcome.Accepted());
    }

    private Task<EventOutcome> ProcessUsageAsync(
        AuthenticatedAgent agent, EventEnvelope envelope, DateTimeOffset now)
    {
        var payload = Deserialize<UsageReconciledPayload>(envelope);
        if (payload is null || payload.Date == default || string.IsNullOrWhiteSpace(payload.ProjectKey)
            || payload.Totals is null)
        {
            return Task.FromResult(Reject("VALIDATION", "usage.reconciled заполнен неполно."));
        }

        db.UsageReconciliations.Add(new UsageReconciliation
        {
            Id = Guid.CreateVersion7(now),
            AgentId = agent.Agent.Id,
            Date = payload.Date,
            ProjectKey = Truncate(payload.ProjectKey, UsageReconciliation.ProjectKeyMaxLength),
            Branch = TruncateNullable(payload.Branch, UsageReconciliation.BranchMaxLength),
            Source = Truncate(payload.Source ?? "devplan-agent", UsageReconciliation.SourceMaxLength),
            Sessions = payload.Totals.Sessions,
            Turns = payload.Totals.Turns,
            ActiveSeconds = payload.Totals.ActiveSeconds,
            TokensInput = payload.Totals.Tokens?.Input ?? 0,
            TokensOutput = payload.Totals.Tokens?.Output ?? 0,
            TokensCacheCreation = payload.Totals.Tokens?.CacheCreation ?? 0,
            TokensCacheRead = payload.Totals.Tokens?.CacheRead ?? 0,
            ReceivedAt = now,
        });
        return Task.FromResult(EventOutcome.Accepted());
    }

    private static string? ValidateSnapshot(SessionSnapshotPayload payload)
    {
        if (string.IsNullOrWhiteSpace(payload.SessionId)
            || payload.SessionId.Length > WorkSession.ExternalIdMaxLength)
        {
            return "session_id обязателен.";
        }

        if (string.IsNullOrWhiteSpace(payload.ProjectKey) || payload.ProjectKey.Length > WorkSession.ProjectKeyMaxLength)
        {
            return "project_key обязателен.";
        }

        if (string.IsNullOrWhiteSpace(payload.RepositoryUrl)
            || payload.RepositoryUrl.Length > WorkSession.RepositoryUrlMaxLength)
        {
            return "repository_url обязателен.";
        }

        if (string.IsNullOrWhiteSpace(payload.Timezone) || payload.Timezone.Length > WorkSession.TimeZoneMaxLength)
        {
            return "timezone обязателен.";
        }

        if (payload.StartedAt == default || payload.EndedAt < payload.StartedAt)
        {
            return "ended_at раньше started_at.";
        }

        if (payload.Revision <= 0)
        {
            return "revision должен быть больше нуля.";
        }

        if (payload.Totals is null || payload.Turns is null || payload.Totals.Turns != payload.Turns.Count)
        {
            return "totals.turns не совпадает с числом ходов.";
        }

        var sessionDuration = (payload.EndedAt - payload.StartedAt).TotalSeconds;
        if (payload.Totals.ActiveSeconds < 0 || payload.Totals.WaitSeconds < 0
            || payload.Totals.BreakSeconds < 0
            || payload.Totals.ActiveSeconds + payload.Totals.WaitSeconds + payload.Totals.BreakSeconds > sessionDuration + 1)
        {
            return "Сумма активного времени, ожидания и перерыва больше длительности сессии.";
        }

        if (!TokensValid(payload.Totals.Tokens) || !TokensValid(payload.Totals.SubagentTokens))
        {
            return "Токены не могут быть отрицательными.";
        }

        foreach (var branch in payload.BranchTokens ?? [])
        {
            if (string.IsNullOrWhiteSpace(branch.Branch)
                || branch.Branch.Length > WorkSessionBranchToken.BranchMaxLength
                || !TokensValid(branch.Tokens)
                || !TokensValid(branch.SubagentTokens))
            {
                return "branch_tokens заполнены неверно.";
            }
        }

        var turnIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var turn in payload.Turns ?? [])
        {
            if (string.IsNullOrWhiteSpace(turn.TurnId) || turn.TurnId.Length > WorkTurn.TurnIdMaxLength)
            {
                return "turn_id обязателен.";
            }

            if (!turnIds.Add(turn.TurnId))
            {
                return $"Повтор turn_id {turn.TurnId}.";
            }

            if (turn.Seq <= 0 || turn.EndedAt < turn.StartedAt || string.IsNullOrWhiteSpace(turn.Model))
            {
                return $"Ход {turn.TurnId} заполнен неверно.";
            }

            var turnDuration = (turn.EndedAt - turn.StartedAt).TotalSeconds;
            if (turn.ActiveSeconds < 0 || turn.WaitSeconds < 0 || turn.BreakSeconds < 0
                || turn.ActiveSeconds + turn.WaitSeconds + turn.BreakSeconds > turnDuration + 1)
            {
                return $"Время хода {turn.TurnId} больше его длительности.";
            }

            if (turn.ToolCalls < 0 || !TokensValid(turn.Tokens))
            {
                return $"Токены или инструменты хода {turn.TurnId} отрицательные.";
            }
        }

        return null;
    }

    private static string? ValidateCommit(CommitPayload payload)
    {
        if (string.IsNullOrWhiteSpace(payload.Sha) || payload.Sha.Length > Commit.ShaMaxLength)
        {
            return "sha обязателен.";
        }

        if (string.IsNullOrWhiteSpace(payload.ProjectKey) || payload.ProjectKey.Length > Commit.ProjectKeyMaxLength)
        {
            return "project_key обязателен.";
        }

        if (string.IsNullOrWhiteSpace(payload.RepositoryUrl)
            || payload.RepositoryUrl.Length > Commit.RepositoryUrlMaxLength)
        {
            return "repository_url обязателен.";
        }

        if (payload.CommittedAt == default || payload.FilesChanged < 0
            || payload.Insertions < 0 || payload.Deletions < 0)
        {
            return "Коммит заполнен неверно.";
        }

        return null;
    }

    private static bool TokensValid(TokenTotals? tokens) =>
        tokens is null || (tokens.Input >= 0 && tokens.Output >= 0
            && tokens.CacheCreation >= 0 && tokens.CacheRead >= 0);

    private static T? Deserialize<T>(EventEnvelope envelope)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(envelope.Payload.GetRawText(), IngestProblems.JsonOptions);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static EventOutcome Reject(string code, string message) =>
        new(EventOutcomeKind.Rejected, code, message);

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string Truncate(string value, int maxLength) =>
        value.Length > maxLength ? value[..maxLength] : value;

    private static string? TruncateNullable(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Truncate(value.Trim(), maxLength);

    [LoggerMessage(LogLevel.Information, "Батч {BatchId} агента {AgentId}: принято {Accepted}, дублей {Duplicates}, отклонено {Rejected}")]
    private static partial void LogBatchProcessed(
        ILogger logger, Guid agentId, string batchId, int accepted, int duplicates, int rejected);

    [LoggerMessage(LogLevel.Warning, "Позднее обновление финальной сессии {SessionId}, ревизия {Revision}")]
    private static partial void LogLateUpdate(ILogger logger, Guid sessionId, int revision);

    [LoggerMessage(LogLevel.Error, "Конфликт сохранения {Entity} в состоянии {State}")]
    private static partial void LogConcurrencyConflict(ILogger logger, string entity, string state);
}

public enum EventOutcomeKind
{
    Accepted,
    Duplicate,
    Rejected,
}

public sealed record EventOutcome(EventOutcomeKind Kind, string? Code, string? Message)
{
    public static EventOutcome Accepted() => new(EventOutcomeKind.Accepted, null, null);

    public static EventOutcome Duplicate() => new(EventOutcomeKind.Duplicate, null, null);
}

public sealed class IngestRequestException(int statusCode, string code, string title, string? detail = null)
    : Exception(title)
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;

    public string Title { get; } = title;

    public string? Detail { get; } = detail;
}
