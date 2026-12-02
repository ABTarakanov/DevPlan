using DevPlan.Api.Auth;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Audit;

/// <summary>
/// Аудит доступен только администратору. Сам просмотр аудита тоже записывается: видно,
/// кто и когда читал журнал.
/// </summary>
[ApiController]
[Route("api/v1/audit")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.AdminOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class AuditController(
    AuditQueries queries,
    AuditService audit,
    UserManager<AppUser> userManager,
    TimeProvider clock) : ControllerBase
{
    /// <summary>Страница аудита с фильтрами; новые записи сверху.</summary>
    [HttpGet]
    [ProducesResponseType<AuditResponse>(StatusCodes.Status200OK)]
    public async Task<AuditResponse> List(
        [FromQuery] string? action,
        [FromQuery] string? entityType,
        [FromQuery] Guid? actorId,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        var filter = new AuditFilter(action, entityType, actorId, from, to, page, pageSize);
        var (items, total) = await queries.ListAsync(filter, HttpContext.RequestAborted);
        var actor = Guid.TryParse(userManager.GetUserId(User), out var actorIdValue)
            ? actorIdValue
            : (Guid?)null;
        await audit.RecordAsync(
            actor,
            AuditActions.AuditView,
            "AuditLog",
            null,
            null,
            new { action, entityType, actorId, page = Math.Max(page, 1), pageSize },
            HttpContext.RequestAborted);
        return new AuditResponse(
            clock.GetUtcNow(),
            items,
            Math.Max(page, 1),
            Math.Clamp(pageSize, 1, 200),
            total);
    }

    /// <summary>Список действий для фильтра на экране.</summary>
    [HttpGet("actions")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<string>> Actions() =>
        await queries.ActionsAsync(HttpContext.RequestAborted);

    /// <summary>Список типов сущностей для фильтра на экране.</summary>
    [HttpGet("entity-types")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<string>> EntityTypes() =>
        await queries.EntityTypesAsync(HttpContext.RequestAborted);
}
