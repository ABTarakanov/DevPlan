using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Auth;

/// <summary>Вход и текущий пользователь. Аутентификация — cookie; токенов в JS нет.</summary>
[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed partial class AuthController(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    ILogger<AuthController> logger) : ControllerBase
{
    private static readonly Lazy<string> DummyPasswordHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString()));

    /// <summary>Шаг 1 входа: логин и пароль.</summary>
    /// <remarks>После 5 неудачных попыток вход блокируется на 15 минут. Если второй фактор не подключён, ответ — <c>TwoFactorSetup</c>.</remarks>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        await signInManager.SignOutAsync();

        var user = await userManager.FindByNameAsync(request.UserName.Trim());
        if (user is null)
        {
            new PasswordHasher<AppUser>().VerifyHashedPassword(new AppUser(), DummyPasswordHash.Value, request.Password);
            LogFailedLogin(logger);
            return InvalidCredentials();
        }

        var result = await signInManager.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            LogLockedOut(logger, user.Id);
            return LockedOut();
        }

        if ((result.Succeeded || result.RequiresTwoFactor) && user.IsBlocked)
        {
            await signInManager.SignOutAsync();
            LogBlockedLogin(logger, user.Id);
            return Blocked();
        }

        if (result.RequiresTwoFactor)
        {
            return new LoginResponse(LoginNextStep.TwoFactorCode);
        }

        if (!result.Succeeded)
        {
            LogFailedLogin(logger);
            return InvalidCredentials();
        }

        LogSignedInForSetup(logger, user.Id);
        return new LoginResponse(LoginNextStep.TwoFactorSetup);
    }

    /// <summary>Выход: cookie удаляется, метка безопасности меняется — все сессии пользователя закрываются.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is not null)
        {
            await userManager.UpdateSecurityStampAsync(user);
            LogSignedOut(logger, user.Id);
        }

        await signInManager.SignOutAsync();
        return NoContent();
    }

    /// <summary>Текущий пользователь. Неполный вход (без второго фактора) тоже виден — для маршрутизации экранов.</summary>
    [HttpGet("me")]
    [Authorize(Policy = AuthPolicies.SignedIn)]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CurrentUserResponse>> Me()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var roles = await userManager.GetRolesAsync(user);
        return new CurrentUserResponse(
            user.Id,
            user.UserName ?? "",
            user.DisplayName,
            UserRoles.FromRoleNames(roles),
            user.TwoFactorEnabled,
            User.HasClaim(AuthClaims.AuthenticationMethod, AuthClaims.MultiFactor));
    }

    /// <summary>Смена своего пароля. Остальные сессии закрываются.</summary>
    [HttpPost("password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return LockedOut();
        }

        if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
        {
            return await TwoFactor.RegisterFailureAsync(userManager, user)
                ? LockedOut()
                : Problem(statusCode: StatusCodes.Status400BadRequest, title: "Неверный текущий пароль.");
        }

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        await signInManager.RefreshSignInAsync(user);
        LogPasswordChanged(logger, user.Id);
        return NoContent();
    }

    private ObjectResult InvalidCredentials() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Неверный логин или пароль.");

    private ObjectResult LockedOut() =>
        Problem(
            statusCode: StatusCodes.Status423Locked,
            title: $"Слишком много неудачных попыток. Вход временно заблокирован на {AuthSetup.LockoutDuration.TotalMinutes:0} минут.");

    private ObjectResult Blocked() =>
        Problem(statusCode: StatusCodes.Status423Locked, title: "Учётная запись заблокирована. Обратитесь к администратору.");

    [LoggerMessage(LogLevel.Warning, "Неудачная попытка входа")]
    private static partial void LogFailedLogin(ILogger logger);

    [LoggerMessage(LogLevel.Warning, "Вход временно заблокирован после серии неудач: пользователь {UserId}")]
    private static partial void LogLockedOut(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Warning, "Заблокированный пользователь пытался войти: {UserId}")]
    private static partial void LogBlockedLogin(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Information, "Вход выполнен, требуется подключение второго фактора: {UserId}")]
    private static partial void LogSignedInForSetup(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Information, "Пароль изменён: пользователь {UserId}")]
    private static partial void LogPasswordChanged(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Information, "Выход: пользователь {UserId}")]
    private static partial void LogSignedOut(ILogger logger, Guid userId);
}
