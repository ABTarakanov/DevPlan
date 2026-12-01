using DevPlan.Api.Auth;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Projects;

/// <summary>
/// Версии плана стадии. Чтение — все полные сессии; создание и утверждение — тимлид+;
/// статус шага — участник стадии или тимлид+, наблюдатель не изменяет данные.
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class StagePlansController(
    DevPlanDbContext db,
    StagePlanQueries queries,
    StagePlanService service,
    UserManager<AppUser> userManager,
    ILogger<StagePlansController> logger) : ControllerBase
{
    /// <summary>История версий плана стадии, от новой к старой.</summary>
    [HttpGet("stages/{stageId:guid}/plans")]
    [ProducesResponseType<IReadOnlyList<StagePlanDetail>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<StagePlanDetail>>> List(Guid stageId)
    {
        if (!await StageExistsAsync(stageId, HttpContext.RequestAborted))
        {
            return NotFound();
        }

        return Ok(await queries.ListForStageAsync(stageId, HttpContext.RequestAborted));
    }

    /// <summary>Активный план стадии или null, если активная версия ещё не утверждена.</summary>
    [HttpGet("stages/{stageId:guid}/plan")]
    [ProducesResponseType<StagePlanDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StagePlanDetail?>> Active(Guid stageId)
    {
        if (!await StageExistsAsync(stageId, HttpContext.RequestAborted))
        {
            return NotFound();
        }

        var plan = await queries.ActiveForStageAsync(stageId, HttpContext.RequestAborted);
        if (plan is not null)
        {
            return plan;
        }

        // Ok(null) превращается в 204; контракт обещает 200 с телом null, пока активная версия не утверждена.
        return new ContentResult
        {
            Content = "null",
            ContentType = "application/json",
            StatusCode = StatusCodes.Status200OK,
        };
    }

    /// <summary>Конкретная версия плана со шагами.</summary>
    [HttpGet("plans/{planId:guid}")]
    [ProducesResponseType<StagePlanDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StagePlanDetail>> GetById(Guid planId)
    {
        var plan = await queries.DetailAsync(planId, HttpContext.RequestAborted);
        return plan is null ? NotFound() : plan;
    }

    /// <summary>Создать новую версию-черновик; при SourcePlanId копируется план той же стадии или проекта.</summary>
    [HttpPost("stages/{stageId:guid}/plans")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<StagePlanDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StagePlanDetail>> Create(
        Guid stageId,
        CreateStagePlanRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var plan = await service.CreateAsync(
                stageId, request, actorId, idempotencyKey, HttpContext.RequestAborted);
            LogPlanCreated(logger, plan.Id, stageId, plan.Version, actorId);
            return CreatedAtAction(nameof(GetById), new { planId = plan.Id }, plan);
        }
        catch (ProjectOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Сохранить черновик: полная замена полей и шагов; активные версии неизменяемы.</summary>
    [HttpPut("plans/{planId:guid}")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<StagePlanDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StagePlanDetail>> UpdateDraft(
        Guid planId,
        UpdateStagePlanRequest request)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var plan = await service.UpdateDraftAsync(
                planId, request, actorId, HttpContext.RequestAborted);
            LogDraftUpdated(logger, plan.Id, plan.Version, actorId);
            return plan;
        }
        catch (ProjectOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Утвердить черновик. При замене активного плана причина обязательна.</summary>
    [HttpPost("plans/{planId:guid}/activate")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<StagePlanDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StagePlanDetail>> Activate(
        Guid planId,
        ActivateStagePlanRequest request)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var plan = await service.ActivateAsync(planId, request, actorId, HttpContext.RequestAborted);
            LogPlanActivated(logger, plan.Id, plan.StageId, plan.Version, actorId);
            return plan;
        }
        catch (ProjectOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Изменить статус шага активного плана; завершение фиксирует дату и автора.</summary>
    [HttpPatch("steps/{stepId:guid}")]
    [ProducesResponseType<StagePlanDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StagePlanDetail>> UpdateStep(
        Guid stepId,
        UpdateStageStepRequest request)
    {
        if (!TryActor(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var plan = await service.UpdateStepAsync(
                stepId,
                request,
                actorId,
                CanManagePlans(),
                !User.IsInRole(AccessRoles.Viewer),
                HttpContext.RequestAborted);
            LogStepUpdated(logger, stepId, request.Status, actorId);
            return plan;
        }
        catch (ProjectOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    private async Task<bool> StageExistsAsync(Guid stageId, CancellationToken cancellationToken) =>
        await db.Stages.AnyAsync(stage => stage.Id == stageId, cancellationToken);

    private bool CanManagePlans() =>
        User.IsInRole(AccessRoles.Admin)
        || User.IsInRole(AccessRoles.Manager)
        || User.IsInRole(AccessRoles.TechLead);

    private bool TryActor(out Guid actorId)
    {
        actorId = Guid.Empty;
        return Guid.TryParse(userManager.GetUserId(User), out actorId) && actorId != Guid.Empty;
    }

    private ObjectResult Problem(int status, string title) => base.Problem(statusCode: status, title: title);

    [LoggerMessage(LogLevel.Information, "Создан план {PlanId} стадии {StageId}, версия {Version}; создал {ActorId}")]
    private static partial void LogPlanCreated(ILogger logger, Guid planId, Guid stageId, int version, Guid actorId);

    [LoggerMessage(LogLevel.Information, "Обновлён черновик плана {PlanId}, версия {Version}; изменил {ActorId}")]
    private static partial void LogDraftUpdated(ILogger logger, Guid planId, int version, Guid actorId);

    [LoggerMessage(LogLevel.Information, "Утверждён план {PlanId} стадии {StageId}, версия {Version}; утвердил {ActorId}")]
    private static partial void LogPlanActivated(ILogger logger, Guid planId, Guid stageId, int version, Guid actorId);

    [LoggerMessage(LogLevel.Information, "Шаг {StepId}: статус {Status}; изменил {ActorId}")]
    private static partial void LogStepUpdated(ILogger logger, Guid stepId, StageStepStatus status, Guid actorId);
}
