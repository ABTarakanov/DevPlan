using DevPlan.Api.Audit;
using DevPlan.Api.Auth;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Metrics;

/// <summary>Пороги прогноза и алертов организации: чтение — тимлид+, изменение — администратор.</summary>
[ApiController]
[Route("api/v1/settings/forecast")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.TechLeadOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class ForecastSettingsController(
    ForecastSettingsService settings,
    AuditService audit,
    UserManager<AppUser> userManager) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ForecastThresholds>(StatusCodes.Status200OK)]
    public async Task<ForecastThresholds> Get() =>
        await settings.GetAsync(HttpContext.RequestAborted);

    [HttpPut]
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [ProducesResponseType<ForecastThresholds>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ForecastThresholds>> Update(
        UpdateForecastSettingsRequest request)
    {
        try
        {
            var before = await settings.GetAsync(HttpContext.RequestAborted);
            var updated = await settings.UpdateAsync(request, HttpContext.RequestAborted);
            var actorId = Guid.TryParse(userManager.GetUserId(User), out var id) ? id : (Guid?)null;
            await audit.RecordAsync(
                actorId,
                AuditActions.SettingsForecastUpdate,
                "Organization",
                Organization.DefaultId.ToString(),
                before,
                updated,
                HttpContext.RequestAborted);
            return updated;
        }
        catch (ForecastSettingsException exception)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: exception.Message);
        }
    }
}
