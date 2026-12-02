using DevPlan.Api.Audit;
using DevPlan.Api.Auth;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Ingest;

/// <summary>
/// Устройства и коды регистрации. Администратор видит все агенты и может выдать код любому пользователю;
/// остальные видят только свои устройства и могут получить код для себя.
/// </summary>
[ApiController]
[Route("api/v1/agents")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class AgentsController(
    DevPlanDbContext db,
    AuditService audit,
    UserManager<AppUser> userManager,
    AgentTokenService tokens,
    IOptions<HarnessOptions> options,
    TimeProvider clock,
    ILogger<AgentsController> logger) : ControllerBase
{
    /// <summary>Список агентов: администратор — все, остальные — только свои.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AgentListItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<AgentListItem>> List()
    {
        var me = await userManager.GetUserAsync(User);
        if (me is null)
        {
            return [];
        }

        var isAdmin = User.IsInRole(AccessRoles.Admin);
        var query = db.Agents.AsNoTracking();
        if (!isAdmin)
        {
            query = query.Where(a => a.UserId == me.Id);
        }

        var agents = await query
            .OrderByDescending(a => a.LastSeenAt)
            .ThenBy(a => a.Name)
            .ToListAsync(HttpContext.RequestAborted);
        var userIds = agents.Select(a => a.UserId).Distinct().ToArray();
        var users = await db.Users
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, HttpContext.RequestAborted);
        var agentIds = agents.Select(a => a.Id).ToArray();
        var prefixes = await db.AgentTokens
            .Where(t => agentIds.Contains(t.AgentId) && t.RevokedAt == null)
            .OrderByDescending(t => t.CreatedAt)
            .GroupBy(t => t.AgentId)
            .Select(g => new { AgentId = g.Key, Prefix = g.Select(t => t.TokenPrefix).First() })
            .ToDictionaryAsync(x => x.AgentId, x => x.Prefix, HttpContext.RequestAborted);
        var now = clock.GetUtcNow();
        return
        [
            .. agents.Select(agent =>
            {
                users.TryGetValue(agent.UserId, out var user);
                prefixes.TryGetValue(agent.Id, out var prefix);
                return new AgentListItem(
                    agent.Id,
                    agent.UserId,
                    user?.UserName ?? "",
                    user?.DisplayName ?? "",
                    agent.Name,
                    agent.MachineId,
                    agent.Os,
                    agent.Version,
                    Status(agent, now),
                    agent.LastSeenAt,
                    agent.LastHeartbeatAt,
                    agent.CreatedAt,
                    prefix);
            }),
        ];
    }

    /// <summary>Одноразовый код регистрации агента. Без user_id — для себя; администратор может указать пользователя.</summary>
    [HttpPost("enrollment-codes")]
    [ProducesResponseType<EnrollmentCodeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EnrollmentCodeResponse>> CreateEnrollmentCode(EnrollmentCodeRequest? request)
    {
        var me = await userManager.GetUserAsync(User);
        if (me is null)
        {
            return Unauthorized();
        }

        var targetId = request?.UserId ?? me.Id;
        var isAdmin = User.IsInRole(AccessRoles.Admin);
        if (targetId != me.Id && !isAdmin)
        {
            return Problem(
                StatusCodes.Status403Forbidden, "Код для другого пользователя может создать только администратор.");
        }

        var target = await userManager.FindByIdAsync(targetId.ToString());
        if (target is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Пользователь не найден.");
        }

        if (target.IsBlocked)
        {
            return Problem(StatusCodes.Status400BadRequest, "Пользователь заблокирован.");
        }

        var (code, expiresAt) = await tokens.CreateEnrollmentCodeAsync(target.Id, HttpContext.RequestAborted);
        LogEnrollmentCode(logger, target.Id, me.Id);
        return new EnrollmentCodeResponse(code, expiresAt);
    }

    /// <summary>Отозвать агент и все его токены. После отзыва агент получает 401.</summary>
    [HttpPost("{id:guid}/revoke")]
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Revoke(Guid id)
    {
        var actor = Guid.TryParse(userManager.GetUserId(User), out var actorId) ? actorId : (Guid?)null;
        var revoked = await tokens.RevokeAgentAsync(id, actor, HttpContext.RequestAborted);
        if (!revoked)
        {
            return Problem(StatusCodes.Status404NotFound, "Агент не найден.");
        }

        await audit.RecordAsync(
            actor,
            AuditActions.AgentRevoke,
            "Agent",
            id.ToString(),
            null,
            new { revoked = true },
            HttpContext.RequestAborted);
        return NoContent();
    }

    private string Status(Agent agent, DateTimeOffset now)
    {
        if (agent.Status == AgentStatus.Revoked)
        {
            return "revoked";
        }

        if (agent.LastSeenAt is null)
        {
            return "offline";
        }

        var age = now - agent.LastSeenAt.Value;
        if (age <= options.Value.OnlineWindow)
        {
            return "online";
        }

        return age <= TimeSpan.FromMinutes(30) ? "idle" : "offline";
    }

    private ObjectResult Problem(int status, string title) =>
        IngestProblems.Create(status, status == StatusCodes.Status404NotFound ? "NOT_FOUND" : "VALIDATION", title);

    [LoggerMessage(LogLevel.Information, "Выдан код регистрации агенту пользователя {UserId}; выдал {ActorId}")]
    private static partial void LogEnrollmentCode(ILogger logger, Guid userId, Guid actorId);
}
