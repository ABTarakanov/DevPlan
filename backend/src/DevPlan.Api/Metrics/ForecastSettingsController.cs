using DevPlan.Api.Auth;
using Microsoft.AspNetCore.Authorization;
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
    ForecastSettingsService settings) : ControllerBase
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
            return await settings.UpdateAsync(request, HttpContext.RequestAborted);
        }
        catch (ForecastSettingsException exception)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: exception.Message);
        }
    }
}
