using DevPlan.Api.Auth;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Metrics;

/// <summary>
/// Алерты: перед чтением условия пересчитываются, чтобы экран не показывал устаревший статус.
/// Подтверждение и закрытие — тимлид+; закрытый алерт при повторе условия создаётся заново.
/// </summary>
[ApiController]
[Route("api/v1/alerts")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.TechLeadOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class AlertsController(
    AlertService service,
    AlertQueries queries,
    UserManager<AppUser> userManager,
    TimeProvider clock,
    ILogger<AlertsController> logger) : ControllerBase
{
    /// <summary>Список алертов; без фильтра — все статусы, сначала открытые и критичные.</summary>
    [HttpGet]
    [ProducesResponseType<AlertsResponse>(StatusCodes.Status200OK)]
    public async Task<AlertsResponse> List(
        [FromQuery] AlertStatus? status,
        [FromQuery] AlertType? type,
        [FromQuery] int take = 200)
    {
        await service.SynchronizeAsync(HttpContext.RequestAborted);
        var items = await queries.ListAsync(
            status, type, take, HttpContext.RequestAborted);
        var counts = await queries.CountsAsync(HttpContext.RequestAborted);
        return new AlertsResponse(clock.GetUtcNow(), items, counts.Open, counts.Acknowledged, counts.Resolved);
    }

    /// <summary>Подтвердить алерт: условие ещё есть, но команда о нём знает.</summary>
    [HttpPost("{id:guid}/acknowledge")]
    [ProducesResponseType<AlertItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AlertItem>> Acknowledge(Guid id)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            await service.AcknowledgeAsync(id, actorId, HttpContext.RequestAborted);
            LogAlertAcknowledged(logger, id, actorId);
            var item = await queries.GetAsync(id, HttpContext.RequestAborted);
            return item is null ? NotFound() : item;
        }
        catch (AlertOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Закрыть алерт вручную; при сохранении условия следующий пересчёт откроет новый.</summary>
    [HttpPost("{id:guid}/resolve")]
    [ProducesResponseType<AlertItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AlertItem>> Resolve(Guid id)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            await service.ResolveAsync(id, actorId, HttpContext.RequestAborted);
            LogAlertResolved(logger, id, actorId);
            var item = await queries.GetAsync(id, HttpContext.RequestAborted);
            return item is null ? NotFound() : item;
        }
        catch (AlertOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    private bool TryActor(out Guid actorId)
    {
        actorId = Guid.Empty;
        return Guid.TryParse(userManager.GetUserId(User), out actorId) && actorId != Guid.Empty;
    }

    private ObjectResult Problem(int status, string title) =>
        base.Problem(statusCode: status, title: title);

    [LoggerMessage(LogLevel.Information, "Алерт {AlertId} подтверждён; пользователь {ActorId}")]
    private static partial void LogAlertAcknowledged(ILogger logger, Guid alertId, Guid actorId);

    [LoggerMessage(LogLevel.Information, "Алерт {AlertId} закрыт; пользователь {ActorId}")]
    private static partial void LogAlertResolved(ILogger logger, Guid alertId, Guid actorId);
}
