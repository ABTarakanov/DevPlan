using DevPlan.Api.Audit;
using DevPlan.Api.Auth;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Retention;

/// <summary>
/// Сроки хранения и ручной запуск очистки — только администратор. Изменение сроков
/// и сама очистка записываются в аудит.
/// </summary>
[ApiController]
[Route("api/v1/settings/retention")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.AdminOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class RetentionSettingsController(
    RetentionSettingsService settings,
    RetentionService retention,
    AuditService audit,
    UserManager<AppUser> userManager,
    TimeProvider clock) : ControllerBase
{
    /// <summary>Текущие сроки хранения.</summary>
    [HttpGet]
    [ProducesResponseType<RetentionSettings>(StatusCodes.Status200OK)]
    public async Task<RetentionSettings> Get() =>
        await settings.GetAsync(HttpContext.RequestAborted);

    /// <summary>Полная замена сроков хранения; действует на новые запуски очистки.</summary>
    [HttpPut]
    [ProducesResponseType<RetentionSettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<RetentionSettings> Put(UpdateRetentionSettingsRequest request)
    {
        var before = await settings.GetAsync(HttpContext.RequestAborted);
        var updated = await settings.UpdateAsync(request, HttpContext.RequestAborted);
        await audit.RecordAsync(
            ActorId(),
            AuditActions.SettingsRetentionUpdate,
            "Organization",
            DevPlan.Domain.Organizations.Organization.DefaultId.ToString(),
            before,
            updated,
            HttpContext.RequestAborted);
        return updated;
    }

    /// <summary>Запустить очистку сейчас, не дожидаясь фоновой задачи.</summary>
    [HttpPost("run")]
    [ProducesResponseType<RetentionRunResponse>(StatusCodes.Status200OK)]
    public async Task<RetentionRunResponse> Run()
    {
        var actorId = ActorId();
        var result = await retention.RunAsync(actorId, HttpContext.RequestAborted);
        return new RetentionRunResponse(
            clock.GetUtcNow(),
            await settings.GetAsync(HttpContext.RequestAborted),
            result);
    }

    private Guid? ActorId() =>
        Guid.TryParse(userManager.GetUserId(User), out var actorId) && actorId != Guid.Empty
            ? actorId
            : null;
}
