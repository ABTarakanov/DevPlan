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
/// Стадии: карточка, создание, изменение, статусы с причиной и архив. Меняют администратор, руководитель
/// и тимлид; читают все полные сессии.
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class StagesController(
    DevPlanDbContext db,
    ProjectQueries queries,
    UserManager<AppUser> userManager,
    TimeProvider clock,
    ILogger<StagesController> logger) : ControllerBase
{
    /// <summary>Список стадий; можно ограничить проектом и включить архив.</summary>
    [HttpGet("stages")]
    [ProducesResponseType<IReadOnlyList<StageListItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<StageListItem>> List(
        [FromQuery] Guid? projectId,
        [FromQuery] bool includeArchived = false) =>
        await queries.ListStagesAsync(projectId, includeArchived, HttpContext.RequestAborted);

    /// <summary>Карточка стадии с фактами, коммитами, участниками и историей статусов.</summary>
    [HttpGet("stages/{id:guid}")]
    [ProducesResponseType<StageDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StageDetail>> Get(Guid id)
    {
        var stage = await queries.StageDetailAsync(
            id,
            HttpContext.RequestAborted,
            CurrentUserId(),
            User.IsInRole(AccessRoles.Admin)
                || User.IsInRole(AccessRoles.Manager)
                || User.IsInRole(AccessRoles.TechLead),
            !User.IsInRole(AccessRoles.Viewer));
        return stage is null ? NotFound() : stage;
    }

    /// <summary>Создать стадию вручную.</summary>
    [HttpPost("projects/{projectId:guid}/stages")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<StageDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StageDetail>> Create(Guid projectId, CreateStageRequest request)
    {
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == projectId, HttpContext.RequestAborted);
        if (project is null)
        {
            return NotFound();
        }

        if (project.Status == ProjectStatus.Archived)
        {
            return Problem(StatusCodes.Status400BadRequest, "Проект в архиве: сначала верните его из архива.");
        }

        var key = request.Key.Trim();
        if (await db.Stages.AnyAsync(
                s => s.ProjectId == projectId && s.Key == key, HttpContext.RequestAborted))
        {
            return Problem(StatusCodes.Status409Conflict, $"Стадия с ключом «{key}» уже есть в проекте.");
        }

        if (request.OwnerId is not null
            && !await db.Users.AnyAsync(u => u.Id == request.OwnerId, HttpContext.RequestAborted))
        {
            return Problem(StatusCodes.Status400BadRequest, "Ответственный не найден.");
        }

        if (request.PlannedEnd < request.PlannedStart)
        {
            return Problem(StatusCodes.Status400BadRequest, "Плановый срок раньше даты начала.");
        }

        var now = clock.GetUtcNow();
        var stage = new Stage
        {
            Id = Guid.CreateVersion7(now),
            ProjectId = projectId,
            Key = key,
            Number = request.Number,
            Title = request.Title.Trim(),
            Status = StageStatus.NotStarted,
            Branch = Truncate(request.Branch, Stage.BranchMaxLength),
            OwnerId = request.OwnerId,
            PlannedStart = request.PlannedStart,
            PlannedEnd = request.PlannedEnd,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = CurrentUserId(),
        };
        db.Stages.Add(stage);
        db.StageStatusHistory.Add(NewHistory(
            stage.Id, null, StageStatus.NotStarted, CurrentUserId(), now, "Стадия создана."));
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        LogStageCreated(logger, stage.Id, projectId, CurrentUserId());
        var detail = await queries.StageDetailAsync(stage.Id, HttpContext.RequestAborted);
        return detail is null
            ? CreatedAtAction(nameof(Get), new { id = stage.Id }, null)
            : CreatedAtAction(nameof(Get), new { id = stage.Id }, detail);
    }

    /// <summary>Изменить шапку стадии: название, ветку, ответственного и плановые даты.</summary>
    [HttpPatch("stages/{id:guid}")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<StageDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StageDetail>> Update(Guid id, UpdateStageRequest request)
    {
        var stage = await db.Stages.SingleOrDefaultAsync(s => s.Id == id, HttpContext.RequestAborted);
        if (stage is null)
        {
            return NotFound();
        }

        if (request.Title is not null && string.IsNullOrWhiteSpace(request.Title))
        {
            return Problem(StatusCodes.Status400BadRequest, "Название стадии не может быть пустым.");
        }

        if (request.OwnerId is not null
            && !await db.Users.AnyAsync(u => u.Id == request.OwnerId, HttpContext.RequestAborted))
        {
            return Problem(StatusCodes.Status400BadRequest, "Ответственный не найден.");
        }

        var start = request.ClearDates ? null : request.PlannedStart ?? stage.PlannedStart;
        var end = request.ClearDates ? null : request.PlannedEnd ?? stage.PlannedEnd;
        if (end < start)
        {
            return Problem(StatusCodes.Status400BadRequest, "Плановый срок раньше даты начала.");
        }

        stage.Title = request.Title?.Trim() ?? stage.Title;
        if (request.ClearBranch)
        {
            stage.Branch = null;
        }
        else if (request.Branch is not null)
        {
            stage.Branch = Truncate(request.Branch, Stage.BranchMaxLength);
        }

        if (request.Number is not null)
        {
            stage.Number = request.Number;
        }

        if (request.ClearOwner)
        {
            stage.OwnerId = null;
        }
        else if (request.OwnerId is not null)
        {
            stage.OwnerId = request.OwnerId;
        }

        stage.PlannedStart = start;
        stage.PlannedEnd = end;
        stage.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        LogStageUpdated(logger, stage.Id, CurrentUserId());
        var detail = await queries.StageDetailAsync(stage.Id, HttpContext.RequestAborted);
        return detail is null ? NotFound() : detail;
    }

    /// <summary>Сменить статус с обязательной причиной; переход сохраняется в истории.</summary>
    [HttpPost("stages/{id:guid}/status")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<StageDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StageDetail>> ChangeStatus(Guid id, ChangeStageStatusRequest request)
    {
        var stage = await db.Stages.SingleOrDefaultAsync(s => s.Id == id, HttpContext.RequestAborted);
        if (stage is null)
        {
            return NotFound();
        }

        if (stage.Status == request.Status)
        {
            return Problem(StatusCodes.Status400BadRequest, "Статус не изменился.");
        }

        var now = clock.GetUtcNow();
        var from = stage.Status;
        stage.Status = request.Status;
        stage.UpdatedAt = now;
        if (request.Status == StageStatus.InProgress && stage.ActualStart is null)
        {
            stage.ActualStart = now;
        }

        if (request.Status is StageStatus.Closed or StageStatus.PartiallyClosed or StageStatus.Cancelled)
        {
            stage.ActualEnd ??= now;
        }
        else
        {
            stage.ActualEnd = null;
        }

        db.StageStatusHistory.Add(NewHistory(
            stage.Id, from, request.Status, CurrentUserId(), now, request.Reason.Trim()));
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        LogStageStatus(logger, stage.Id, from, request.Status, CurrentUserId());
        var detail = await queries.StageDetailAsync(stage.Id, HttpContext.RequestAborted);
        return detail is null ? NotFound() : detail;
    }

    /// <summary>Архивировать стадию с причиной; факты сохраняются.</summary>
    [HttpPost("stages/{id:guid}/archive")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Archive(Guid id, ArchiveRequest request)
    {
        var stage = await db.Stages.SingleOrDefaultAsync(s => s.Id == id, HttpContext.RequestAborted);
        if (stage is null)
        {
            return NotFound();
        }

        var now = clock.GetUtcNow();
        stage.ArchivedAt = now;
        stage.ArchivedBy = CurrentUserId();
        stage.ArchiveReason = request.Reason.Trim();
        stage.UpdatedAt = now;
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        LogStageArchived(logger, stage.Id, CurrentUserId());
        return NoContent();
    }

    /// <summary>Вернуть стадию из архива.</summary>
    [HttpPost("stages/{id:guid}/unarchive")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unarchive(Guid id)
    {
        var stage = await db.Stages.SingleOrDefaultAsync(s => s.Id == id, HttpContext.RequestAborted);
        if (stage is null)
        {
            return NotFound();
        }

        stage.ArchivedAt = null;
        stage.ArchivedBy = null;
        stage.ArchiveReason = null;
        stage.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        return NoContent();
    }

    private static StageStatusHistory NewHistory(
        Guid stageId, StageStatus? from, StageStatus to, Guid? actor, DateTimeOffset now, string reason) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            StageId = stageId,
            FromStatus = from,
            ToStatus = to,
            ChangedBy = actor,
            ChangedAt = now,
            Reason = reason.Length > StageStatusHistory.ReasonMaxLength
                ? reason[..StageStatusHistory.ReasonMaxLength]
                : reason,
        };

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(userManager.GetUserId(User), out var id) ? id : null;

    private ObjectResult Problem(int status, string title) => base.Problem(statusCode: status, title: title);

    [LoggerMessage(LogLevel.Information, "Создана стадия {StageId} проекта {ProjectId}; создал {ActorId}")]
    private static partial void LogStageCreated(ILogger logger, Guid stageId, Guid projectId, Guid? actorId);

    [LoggerMessage(LogLevel.Information, "Изменена стадия {StageId}; изменил {ActorId}")]
    private static partial void LogStageUpdated(ILogger logger, Guid stageId, Guid? actorId);

    [LoggerMessage(LogLevel.Information, "Стадия {StageId}: статус {From} → {To}; изменил {ActorId}")]
    private static partial void LogStageStatus(
        ILogger logger, Guid stageId, StageStatus from, StageStatus to, Guid? actorId);

    [LoggerMessage(LogLevel.Information, "Стадия {StageId} архивирована; администратор {ActorId}")]
    private static partial void LogStageArchived(ILogger logger, Guid stageId, Guid? actorId);
}
