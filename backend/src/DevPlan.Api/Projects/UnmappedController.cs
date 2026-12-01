using DevPlan.Api.Auth;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Projects;

/// <summary>
/// Очередь unmapped: ветки и репозитории, которые не удалось привязать к проекту или стадии.
/// Читают все полные сессии, разбирают — администратор, руководитель и тимлид.
/// </summary>
[ApiController]
[Route("api/v1/unmapped")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class UnmappedController(
    ProjectQueries queries,
    UnmappedService service,
    UserManager<AppUser> userManager) : ControllerBase
{
    /// <summary>Активность без стадии, кроме проигнорированных веток.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UnmappedItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<UnmappedItem>> List() =>
        await queries.UnmappedAsync(HttpContext.RequestAborted);

    /// <summary>Привязать ветку к существующей стадии; правило запоминается.</summary>
    [HttpPost("link")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Link(LinkUnmappedRequest request)
    {
        try
        {
            await service.LinkAsync(
                request.StageId,
                request.RepositoryUrl,
                request.Branch,
                CurrentUserId(),
                HttpContext.RequestAborted);
            return NoContent();
        }
        catch (ProjectOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Создать стадию из unmapped-ветки и сразу привязать активность.</summary>
    [HttpPost("create-stage")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType<StageDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StageDetail>> CreateStage(CreateStageFromUnmappedRequest request)
    {
        try
        {
            var stageId = await service.CreateStageAsync(
                request.ProjectId,
                request.RepositoryUrl,
                request.Branch,
                request.Key,
                request.Title,
                CurrentUserId(),
                HttpContext.RequestAborted);
            var detail = await queries.StageDetailAsync(stageId, HttpContext.RequestAborted);
            return detail is null
                ? Problem(StatusCodes.Status404NotFound, "Стадия не найдена после создания.")
                : StatusCode(StatusCodes.Status201Created, detail);
        }
        catch (ProjectOperationException exception)
        {
            return Problem(exception.StatusCode, exception.Title);
        }
    }

    /// <summary>Игнорировать ветку: она больше не попадает в очередь.</summary>
    [HttpPost("ignore")]
    [Authorize(Policy = AuthPolicies.TechLeadOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Ignore(IgnoreUnmappedRequest request)
    {
        await service.IgnoreAsync(request.RepositoryUrl, request.Branch, HttpContext.RequestAborted);
        return NoContent();
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(userManager.GetUserId(User), out var id) ? id : null;

    private ObjectResult Problem(int status, string title) => base.Problem(statusCode: status, title: title);
}
