using DevPlan.Api.Audit;
using DevPlan.Api.Auth;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Security;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Security;

/// <summary>
/// «Настройки → Безопасность»: второй фактор при входе — на всю систему, меняет только администратор. Смена — в историю
/// и в лог. Читать настройки и историю тоже может только администратор; остальным достаточно <c>TwoFactorRequired</c>
/// в <c>/api/v1/auth/me</c>.
/// </summary>
[ApiController]
[Route("api/v1/settings/security")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.AdminOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class SecuritySettingsController(
    SecuritySettingsStore settings,
    DevPlanDbContext db,
    AuditService audit,
    UserManager<AppUser> userManager,
    IWebHostEnvironment environment,
    ILogger<SecuritySettingsController> logger) : ControllerBase
{
    /// <summary>Историю на экране — последние записи.</summary>
    public const int HistoryLimit = 20;

    /// <summary>Настройки доступа.</summary>
    [HttpGet]
    [ProducesResponseType<SecuritySettingsResponse>(StatusCodes.Status200OK)]
    public async Task<SecuritySettingsResponse> Get() =>
        ToResponse(await settings.IsTwoFactorRequiredAsync(HttpContext.RequestAborted));

    /// <summary>
    /// Включить или выключить второй фактор при входе для всех. Выключен — вход по логину и паролю; включили обратно —
    /// сессии без второго фактора сразу теряют доступ к данным.
    /// </summary>
    [HttpPut]
    [ProducesResponseType<SecuritySettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<SecuritySettingsResponse> Put(SecuritySettingsRequest request)
    {
        var actor = Guid.TryParse(userManager.GetUserId(User), out var id) ? id : (Guid?)null;
        var changed = await settings.SetTwoFactorRequiredAsync(
            request.TwoFactorRequired, actor, SecuritySettingSource.Interface, HttpContext.RequestAborted);
        if (changed)
        {
            LogChanged(logger, request.TwoFactorRequired, actor);
            await audit.RecordAsync(
                actor,
                AuditActions.SettingsSecurityUpdate,
                "SecuritySettings",
                SecuritySetting.SingletonId.ToString(),
                null,
                new { request.TwoFactorRequired },
                HttpContext.RequestAborted);
        }

        return ToResponse(request.TwoFactorRequired);
    }

    /// <summary>Последние изменения настроек доступа (новые сверху).</summary>
    [HttpGet("history")]
    [ProducesResponseType<IReadOnlyList<SecuritySettingChangeResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<SecuritySettingChangeResponse>> History() =>
        await (from change in db.Set<SecuritySettingChange>()
               join user in db.Users on change.ChangedBy equals user.Id into users
               from user in users.DefaultIfEmpty()
               orderby change.ChangedAt descending
               select new SecuritySettingChangeResponse(
                   change.ChangedAt,
                   change.Source,
                   user == null ? null : user.DisplayName,
                   change.Setting,
                   change.FromValue,
                   change.ToValue))
            .Take(HistoryLimit)
            .ToListAsync(HttpContext.RequestAborted);

    private SecuritySettingsResponse ToResponse(bool twoFactorRequired) =>
        new(twoFactorRequired, environment.IsDevelopment());

    [LoggerMessage(LogLevel.Warning, "Второй фактор при входе: обязателен = {TwoFactorRequired}; изменил {ActorId}")]
    private static partial void LogChanged(ILogger logger, bool twoFactorRequired, Guid? actorId);
}

/// <summary>Настройки доступа.</summary>
/// <param name="TwoFactorRequired">Второй фактор при входе обязателен.</param>
/// <param name="DevelopmentEnvironment">
/// API работает в окружении разработки (<c>Development</c>); иначе выключенный второй фактор — предупреждение красным.
/// </param>
public sealed record SecuritySettingsResponse(bool TwoFactorRequired, bool DevelopmentEnvironment);

/// <summary>Смена настроек доступа.</summary>
public sealed record SecuritySettingsRequest
{
    /// <summary>Второй фактор при входе обязателен.</summary>
    public required bool TwoFactorRequired { get; init; }
}

/// <summary>Запись истории настроек доступа.</summary>
/// <param name="ChangedAt">Когда (UTC).</param>
/// <param name="Source">Откуда: экран или консольная команда.</param>
/// <param name="ChangedByName">Кто (имя для интерфейса); пусто — консольная команда.</param>
/// <param name="Setting">Настройка (<c>TwoFactorRequired</c>).</param>
/// <param name="FromValue">Было.</param>
/// <param name="ToValue">Стало.</param>
public sealed record SecuritySettingChangeResponse(
    DateTimeOffset ChangedAt,
    SecuritySettingSource Source,
    string? ChangedByName,
    string Setting,
    bool FromValue,
    bool ToValue);
