using DevPlan.Api.Auth;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Users;

/// <summary>Пользователи (стадия 00): список, создание, блокировка, сброс второго фактора.</summary>
[ApiController]
[Route("api/v1/users")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.AdminOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed partial class UsersController(
    UserManager<AppUser> userManager,
    TimeProvider clock,
    ILogger<UsersController> logger) : ControllerBase
{
    /// <summary>Список пользователей организации.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UserListItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<UserListItem>> List()
    {
        var users = await userManager.Users.OrderBy(u => u.UserName).ToListAsync(HttpContext.RequestAborted);
        var result = new List<UserListItem>(users.Count);
        foreach (var user in users)
        {
            var roles = await userManager.GetRolesAsync(user);
            result.Add(ToItem(user, UserRoles.FromRoleNames(roles)));
        }

        return result;
    }

    /// <summary>Создать пользователя. Пароль задаёт администратор; при первом входе пользователь подключит второй фактор.</summary>
    [HttpPost]
    [ProducesResponseType<UserListItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<UserListItem>> Create(CreateUserRequest request)
    {
        if (!Enum.IsDefined(request.Role))
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Недопустимая роль.");
        }

        var user = new AppUser
        {
            UserName = request.UserName.Trim(),
            DisplayName = request.DisplayName.Trim(),
            OrganizationId = Organization.DefaultId,
            TimeZone = string.IsNullOrWhiteSpace(request.TimeZone) ? "Europe/Moscow" : request.TimeZone.Trim(),
            LockoutEnabled = true,
        };
        var created = await userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            return Failed(created);
        }

        var role = await userManager.AddToRoleAsync(user, UserRoles.ToRoleName(request.Role));
        if (!role.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return Failed(role);
        }

        LogCreated(logger, user.Id, request.Role, CurrentUserId());
        return StatusCode(StatusCodes.Status201Created, ToItem(user, request.Role));
    }

    /// <summary>Заблокировать: пользователь не войдёт, его сессии закроются.</summary>
    [HttpPost("{id:guid}/block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Block(Guid id)
    {
        if (id == CurrentUserId())
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Себя заблокировать нельзя.");
        }

        return await ChangeBlockedAsync(id, blocked: true);
    }

    /// <summary>Разблокировать.</summary>
    [HttpPost("{id:guid}/unblock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Unblock(Guid id) => ChangeBlockedAsync(id, blocked: false);

    /// <summary>Сбросить второй фактор (потерян телефон): при следующем входе пользователь подключит приложение заново.</summary>
    [HttpPost("{id:guid}/reset-two-factor")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResetTwoFactor(Guid id)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return NotFoundProblem();
        }

        var result = await TwoFactor.ResetAsync(userManager, user);
        if (!result.Succeeded)
        {
            return Failed(result);
        }

        LogTwoFactorReset(logger, user.Id, CurrentUserId());
        return NoContent();
    }

    private async Task<IActionResult> ChangeBlockedAsync(Guid id, bool blocked)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return NotFoundProblem();
        }

        user.IsBlocked = blocked;
        var updated = await userManager.UpdateAsync(user);
        if (updated.Succeeded && blocked)
        {
            updated = await userManager.UpdateSecurityStampAsync(user);
        }

        if (!updated.Succeeded)
        {
            return Failed(updated);
        }

        LogBlockChanged(logger, user.Id, blocked, CurrentUserId());
        return NoContent();
    }

    private UserListItem ToItem(AppUser user, UserRole role) => new(
        user.Id,
        user.UserName ?? "",
        user.DisplayName,
        role,
        user.IsBlocked,
        user.TwoFactorEnabled,
        user.LockoutEnd > clock.GetUtcNow() ? user.LockoutEnd : null);

    private Guid? CurrentUserId() => Guid.TryParse(userManager.GetUserId(User), out var id) ? id : null;

    private ObjectResult Failed(IdentityResult result) =>
        Problem(statusCode: StatusCodes.Status400BadRequest, title: string.Join(" ", result.Errors.Select(e => e.Description)));

    private ObjectResult NotFoundProblem() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Пользователь не найден.");

    [LoggerMessage(LogLevel.Information, "Создан пользователь {UserId} с ролью {Role}; создал {ActorId}")]
    private static partial void LogCreated(ILogger logger, Guid userId, UserRole role, Guid? actorId);

    [LoggerMessage(LogLevel.Information, "Пользователь {UserId}: блокировка = {Blocked}; изменил {ActorId}")]
    private static partial void LogBlockChanged(ILogger logger, Guid userId, bool blocked, Guid? actorId);

    [LoggerMessage(LogLevel.Information, "Сброшен второй фактор пользователя {UserId}; сбросил {ActorId}")]
    private static partial void LogTwoFactorReset(ILogger logger, Guid userId, Guid? actorId);
}
