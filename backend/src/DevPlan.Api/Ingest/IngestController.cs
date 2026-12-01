using System.Security.Claims;
using System.Text.Json;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Ingest;

/// <summary>Ingestion API агента: регистрация, конфигурация, батчи, здоровье и сверка.</summary>
[ApiController]
[Route("ingest/v1")]
[Produces("application/json")]
public sealed class IngestController(
    AgentTokenService tokens,
    IngestBatchService batches,
    DevPlanDbContext db,
    IOptions<HarnessOptions> options,
    TimeProvider clock) : ControllerBase
{
    /// <summary>Обмен одноразового кода на токен агента.</summary>
    [HttpPost("enroll")]
    [AllowAnonymous]
    [RequestSizeLimit(64 * 1024)]
    [ProducesResponseType<EnrollmentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status410Gone)]
    public async Task<IActionResult> Enroll(EnrollmentRequest request)
    {
        var result = await tokens.EnrollAsync(request, HttpContext.RequestAborted);
        if (!result.Succeeded)
        {
            return result.Failure switch
            {
                EnrollmentFailure.InvalidCode => Problem(
                    StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Код регистрации недействителен."),
                EnrollmentFailure.AlreadyUsed => Problem(
                    StatusCodes.Status409Conflict, "CONFLICT", "Код регистрации уже использован."),
                EnrollmentFailure.Expired => Problem(
                    StatusCodes.Status410Gone, "ENROLLMENT_EXPIRED", "Код регистрации истёк. Получите новый."),
                _ => Problem(
                    StatusCodes.Status403Forbidden, "FORBIDDEN", "Пользователь недоступен для регистрации."),
            };
        }

        var agentId = result.AgentId!.Value;
        return StatusCode(StatusCodes.Status201Created, new EnrollmentResponse(
            agentId,
            result.AgentToken!,
            result.TokenExpiresAt!.Value,
            await BuildConfigAsync(agentId, HttpContext.RequestAborted)));
    }

    /// <summary>Конфигурация агента: интервалы, пороги, приватность и проекты.</summary>
    [HttpGet("config")]
    [Authorize(AuthenticationSchemes = AgentAuth.Scheme, Policy = AgentAuth.ConfigPolicy)]
    [ProducesResponseType<AgentConfigResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AgentConfigResponse>> Config()
    {
        var agent = AuthenticatedAgent();
        return await BuildConfigAsync(agent.Agent.Id, HttpContext.RequestAborted);
    }

    /// <summary>Батч событий. 202 — батч принят, часть событий может быть отклонена.</summary>
    [HttpPost("batches")]
    [Authorize(AuthenticationSchemes = AgentAuth.Scheme, Policy = AgentAuth.IngestPolicy)]
    [EnableRateLimiting("ingest")]
    [RequestSizeLimit(HarnessOptions.DefaultBatchMaxBytes)]
    [ProducesResponseType<BatchResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Batches(BatchRequest request)
    {
        try
        {
            var response = await batches.ProcessAsync(AuthenticatedAgent(), request, HttpContext.RequestAborted);
            return Accepted(response);
        }
        catch (IngestRequestException exception)
        {
            return Problem(exception.StatusCode, exception.Code, exception.Title, exception.Detail);
        }
    }

    /// <summary>Доступность сервиса и время сервера для агента.</summary>
    [HttpGet("health")]
    [AllowAnonymous]
    [ProducesResponseType<IngestHealthResponse>(StatusCodes.Status200OK)]
    public IngestHealthResponse Health() =>
        new("ok", clock.GetUtcNow());

    /// <summary>Серверные итоги по ветке и периоду для команды <c>devplan reconcile</c>.</summary>
    [HttpGet("reconciliation")]
    [Authorize(AuthenticationSchemes = AgentAuth.Scheme, Policy = AgentAuth.ConfigPolicy)]
    [ProducesResponseType<ReconciliationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ReconciliationResponse>> Reconciliation(
        [FromQuery] string? branch,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to)
    {
        if (string.IsNullOrWhiteSpace(branch) || from is null || to is null || to < from)
        {
            return Problem(
                StatusCodes.Status400BadRequest, "VALIDATION", "Укажите branch, from и to (to не раньше from).");
        }

        var agent = AuthenticatedAgent();
        var fromTime = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toTime = new DateTimeOffset(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var rows = await (
                from turn in db.WorkTurns
                join session in db.WorkSessions on turn.SessionId equals session.Id
                where session.AgentId == agent.Agent.Id
                      && turn.Branch == branch
                      && turn.StartedAt >= fromTime
                      && turn.StartedAt < toTime
                select new { turn, session.Id })
            .ToListAsync(HttpContext.RequestAborted);
        var branchTokens = await (
                from token in db.WorkSessionBranchTokens
                join session in db.WorkSessions on token.SessionId equals session.Id
                where session.AgentId == agent.Agent.Id
                      && token.Branch == branch
                      && session.StartedAt < toTime
                      && session.EndedAt >= fromTime
                select token)
            .ToListAsync(HttpContext.RequestAborted);

        var sessions = rows.Select(r => r.Id).Distinct().Count();
        var tokens = branchTokens.Count > 0
            ? new TokenTotals
            {
                Input = branchTokens.Sum(t => t.TokensInput),
                Output = branchTokens.Sum(t => t.TokensOutput),
                CacheCreation = branchTokens.Sum(t => t.TokensCacheCreation),
                CacheRead = branchTokens.Sum(t => t.TokensCacheRead),
            }
            : new TokenTotals
            {
                Input = rows.Sum(r => r.turn.TokensInput),
                Output = rows.Sum(r => r.turn.TokensOutput),
                CacheCreation = rows.Sum(r => r.turn.TokensCacheCreation),
                CacheRead = rows.Sum(r => r.turn.TokensCacheRead),
            };
        return new ReconciliationResponse(
            branch,
            from.Value,
            to.Value,
            sessions,
            rows.Count,
            rows.Sum(r => r.turn.ActiveSeconds),
            rows.Sum(r => r.turn.WaitSeconds) + rows.Sum(r => r.turn.WaitBeforeSeconds),
            rows.Sum(r => r.turn.BreakSeconds) + rows.Sum(r => r.turn.BreakBeforeSeconds),
            tokens);
    }

    private async Task<AgentConfigResponse> BuildConfigAsync(Guid agentId, CancellationToken cancellationToken)
    {
        var projects = await (
                from project in db.Projects.AsNoTracking()
                join repository in db.ProjectRepositories.AsNoTracking() on project.Id equals repository.ProjectId
                where project.Status == ProjectStatus.Active
                orderby project.Key, repository.Url
                select new { project.Key, repository.Url, repository.StagePattern, repository.FixPattern })
            .ToListAsync(cancellationToken);

        return new(
            "1.0",
            agentId,
            options.Value.HeartbeatIntervalSeconds,
            options.Value.SnapshotIntervalSeconds,
            options.Value.IdleGapSeconds,
            options.Value.BreakGapSeconds,
            options.Value.BatchMaxEvents,
            options.Value.BatchMaxBytes,
            options.Value.MinAgentVersion,
            new PrivacyResponse(
                options.Value.SendCommitSubject,
                options.Value.SendCommitAuthor,
                options.Value.SendToolNames),
            projects
                .Select(item => new AgentProjectResponse(item.Key, item.Url, item.StagePattern, item.FixPattern))
                .ToList(),
            clock.GetUtcNow());
    }

    private AuthenticatedAgent AuthenticatedAgent() =>
        (AuthenticatedAgent)HttpContext.Items[AgentAuth.AuthenticatedAgentItem]!;

    private ObjectResult Problem(int status, string code, string title, string? detail = null) =>
        IngestProblems.Create(status, code, title, detail);
}

public sealed record IngestHealthResponse(
    [property: System.Text.Json.Serialization.JsonPropertyName("status")] string Status,
    [property: System.Text.Json.Serialization.JsonPropertyName("server_time")] DateTimeOffset ServerTime);
