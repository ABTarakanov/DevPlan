using DevPlan.Api.Auth;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Workload;

/// <summary>
/// Занятость: присутствие команды, карточка сотрудника, ручные отметки и отсутствия.
/// Загрузку команды видит тимлид+, свою карточку — любой сотрудник, свои ручные отметки и
/// отсутствия правит сам сотрудник, чужие — тимлид+.
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class WorkloadController(
    WorkloadQueries queries,
    WorkloadService service,
    UserManager<AppUser> userManager,
    TimeProvider clock,
    ILogger<WorkloadController> logger) : ControllerBase
{
    /// <summary>Загрузка команды за период: присутствие, текущая стадия, дневные агрегаты и итоги.</summary>
    [HttpGet("workload")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<WorkloadTeamResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<WorkloadTeamResponse>> Team(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? projectId)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        var today = await TodayAsync(actorId);
        var range = ResolveRange(from, to, today);
        if (range is null)
        {
            return Problem(StatusCodes.Status400BadRequest, "Период задан неверно.");
        }

        var (rangeFrom, rangeTo) = range.Value;
        var response = await queries.TeamAsync(
            rangeFrom,
            rangeTo,
            projectId,
            actorId,
            CanManage(),
            HttpContext.RequestAborted);
        LogTeamViewed(logger, actorId, rangeFrom, rangeTo, projectId);
        return response;
    }

    /// <summary>Карточка сотрудника: дневные агрегаты, сессии, стадии, ручные отметки и отсутствия.</summary>
    [HttpGet("developers/{userId:guid}/workload")]
    [ProducesResponseType<DeveloperWorkloadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DeveloperWorkloadResponse>> Developer(
        Guid userId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        if (userId != actorId && !CanManage())
        {
            return Problem(StatusCodes.Status403Forbidden, "Чужую карточку видит только тимлид.");
        }

        var today = await TodayAsync(userId);
        var range = ResolveRange(from, to, today);
        if (range is null)
        {
            return Problem(StatusCodes.Status400BadRequest, "Период задан неверно.");
        }

        var (rangeFrom, rangeTo) = range.Value;
        var response = await queries.DeveloperAsync(
            userId, rangeFrom, rangeTo, actorId, CanManage(), HttpContext.RequestAborted);
        return response is null ? NotFound() : response;
    }

    /// <summary>Отсутствия сотрудника за период: свои — любому, чужие — тимлиду+.</summary>
    [HttpGet("absences")]
    [ProducesResponseType<IReadOnlyList<AbsenceItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<AbsenceItem>>> Absences(
        [FromQuery] Guid? userId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        var targetUserId = userId ?? actorId;
        if (targetUserId != actorId && !CanManage())
        {
            return Problem(StatusCodes.Status403Forbidden, "Чужие отсутствия видит только тимлид.");
        }

        var today = await TodayAsync(targetUserId);
        var range = ResolveRange(from, to, today);
        if (range is null)
        {
            return Problem(StatusCodes.Status400BadRequest, "Период задан неверно.");
        }

        var (rangeFrom, rangeTo) = range.Value;
        var rows = await queries.AbsencesAsync(
            targetUserId, rangeFrom, rangeTo, actorId, CanManage(), HttpContext.RequestAborted);
        return rows is null ? NotFound() : Ok(rows);
    }

    /// <summary>Новая ручная отметка. Повтор с тем же <c>Idempotency-Key</c> возвращает созданную.</summary>
    [HttpPost("manual-time")]
    [ProducesResponseType<ManualTimeEntryItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ManualTimeEntryItem>> CreateManualTime(CreateManualTimeRequest request)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var item = await service.CreateManualTimeAsync(
                request,
                actorId,
                CanManage(),
                Request.Headers["Idempotency-Key"].FirstOrDefault(),
                HttpContext.RequestAborted);
            LogManualTimeCreated(logger, item.Id, item.UserId, item.Minutes, actorId);
            return CreatedAtAction(nameof(Developer), new { userId = item.UserId }, item);
        }
        catch (WorkloadOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Изменение ручной отметки: своя — в пределах семи дней, чужая — тимлид+.</summary>
    [HttpPatch("manual-time/{id:guid}")]
    [ProducesResponseType<ManualTimeEntryItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ManualTimeEntryItem>> UpdateManualTime(
        Guid id, UpdateManualTimeRequest request)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            return await service.UpdateManualTimeAsync(
                id, request, actorId, CanManage(), HttpContext.RequestAborted);
        }
        catch (WorkloadOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Удаление ручной отметки по тем же правилам, что и изменение.</summary>
    [HttpDelete("manual-time/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteManualTime(Guid id)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            await service.DeleteManualTimeAsync(id, actorId, CanManage(), HttpContext.RequestAborted);
            return NoContent();
        }
        catch (WorkloadOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Новое отсутствие; минуты в день не заданы — вычитается полный день.</summary>
    [HttpPost("absences")]
    [ProducesResponseType<AbsenceItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AbsenceItem>> CreateAbsence(CreateAbsenceRequest request)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var item = await service.CreateAbsenceAsync(
                request, actorId, CanManage(), HttpContext.RequestAborted);
            LogAbsenceCreated(logger, item.Id, item.UserId, item.FromDate, item.ToDate, actorId);
            return CreatedAtAction(nameof(Absences), new { userId = item.UserId }, item);
        }
        catch (WorkloadOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Изменение отсутствия.</summary>
    [HttpPatch("absences/{id:guid}")]
    [ProducesResponseType<AbsenceItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AbsenceItem>> UpdateAbsence(Guid id, UpdateAbsenceRequest request)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            return await service.UpdateAbsenceAsync(
                id, request, actorId, CanManage(), HttpContext.RequestAborted);
        }
        catch (WorkloadOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Удаление отсутствия.</summary>
    [HttpDelete("absences/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAbsence(Guid id)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            await service.DeleteAbsenceAsync(id, actorId, CanManage(), HttpContext.RequestAborted);
            return NoContent();
        }
        catch (WorkloadOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    private async Task<DateOnly> TodayAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return WorkloadTime.Today(
            clock.GetUtcNow(), WorkloadTime.Resolve(user?.TimeZone));
    }

    private static (DateOnly From, DateOnly To)? ResolveRange(
        DateOnly? from, DateOnly? to, DateOnly today)
    {
        var rangeTo = to ?? today;
        var rangeFrom = from ?? rangeTo.AddDays(-6);
        if (rangeFrom > rangeTo || rangeTo.DayNumber - rangeFrom.DayNumber > 61)
        {
            return null;
        }

        return (rangeFrom, rangeTo);
    }

    private bool CanManage() =>
        User.IsInRole(AccessRoles.Admin)
        || User.IsInRole(AccessRoles.Manager)
        || User.IsInRole(AccessRoles.TechLead);

    private bool TryActor(out Guid actorId)
    {
        actorId = Guid.Empty;
        return Guid.TryParse(userManager.GetUserId(User), out actorId) && actorId != Guid.Empty;
    }

    private ObjectResult Problem(int status, string title) =>
        base.Problem(statusCode: status, title: title);

    [LoggerMessage(LogLevel.Information, "Загрузка команды за {From}—{To} (проект {ProjectId}) смотрит {ActorId}")]
    private static partial void LogTeamViewed(
        ILogger logger, Guid actorId, DateOnly from, DateOnly to, Guid? projectId);

    [LoggerMessage(LogLevel.Information, "Ручная отметка {EntryId} сотрудника {UserId}: {Minutes} мин; создал {ActorId}")]
    private static partial void LogManualTimeCreated(
        ILogger logger, Guid entryId, Guid userId, int minutes, Guid actorId);

    [LoggerMessage(LogLevel.Information, "Отсутствие {AbsenceId} сотрудника {UserId}: {From}—{To}; создал {ActorId}")]
    private static partial void LogAbsenceCreated(
        ILogger logger, Guid absenceId, Guid userId, DateOnly from, DateOnly to, Guid actorId);
}
