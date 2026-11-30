using System.Security.Claims;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Auth;

/// <summary>Второй фактор (TOTP): шаг кода при входе, подключение приложения, коды восстановления.</summary>
[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed partial class TwoFactorController(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    IConfiguration configuration,
    ILogger<TwoFactorController> logger) : ControllerBase
{
    /// <summary>Шаг 2 входа: код из приложения-аутентификатора.</summary>
    [HttpPost("login/two-factor")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked)]
    public async Task<ActionResult<LoginResponse>> LoginWithCode(TwoFactorCodeRequest request)
    {
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
        {
            return StepExpired();
        }

        if (user.IsBlocked)
        {
            await signInManager.SignOutAsync();
            return Problem(statusCode: StatusCodes.Status423Locked, title: "Учётная запись заблокирована. Обратитесь к администратору.");
        }

        var result = await signInManager.TwoFactorAuthenticatorSignInAsync(
            TotpAuthenticatorTokenProvider.Normalize(request.Code), isPersistent: false, rememberClient: false);
        return SignInOutcome(result, user, "код приложения");
    }

    /// <summary>Шаг 2 входа: код восстановления. Каждый код действует один раз.</summary>
    [HttpPost("login/recovery-code")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked)]
    public async Task<ActionResult<LoginResponse>> LoginWithRecoveryCode(TwoFactorCodeRequest request)
    {
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
        {
            return StepExpired();
        }

        if (user.IsBlocked)
        {
            await signInManager.SignOutAsync();
            return Problem(statusCode: StatusCodes.Status423Locked, title: "Учётная запись заблокирована. Обратитесь к администратору.");
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return SignInOutcome(Microsoft.AspNetCore.Identity.SignInResult.LockedOut, user, "код восстановления");
        }

        var code = new string([.. request.Code.Where(c => !char.IsWhiteSpace(c))]).ToUpperInvariant();
        var result = await signInManager.TwoFactorRecoveryCodeSignInAsync(code);
        if (!result.Succeeded && await TwoFactor.RegisterFailureAsync(userManager, user))
        {
            result = Microsoft.AspNetCore.Identity.SignInResult.LockedOut;
        }

        return SignInOutcome(result, user, "код восстановления");
    }

    /// <summary>Подключение приложения: ключ и адрес для QR. Повторный вызов до подтверждения возвращает тот же ключ.</summary>
    [HttpPost("two-factor/setup")]
    [Authorize(Policy = AuthPolicies.SignedIn)]
    [ProducesResponseType<TwoFactorSetupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TwoFactorSetupResponse>> Setup()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (user.TwoFactorEnabled)
        {
            return AlreadyEnabled();
        }

        var (key, created) = await TwoFactor.EnsureAuthenticatorKeyAsync(userManager, user);
        if (created)
        {
            await signInManager.RefreshSignInAsync(user);
        }

        var issuer = configuration["Auth:TotpIssuer"] ?? "DevPlan";
        return new TwoFactorSetupResponse(TwoFactor.FormatKey(key), TwoFactor.AuthenticatorUri(issuer, user.UserName ?? "", key));
    }

    /// <summary>Подтверждение подключения кодом: фактор включается, сессия становится полной, выдаются коды восстановления.</summary>
    [HttpPost("two-factor/enable")]
    [Authorize(Policy = AuthPolicies.SignedIn)]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RecoveryCodesResponse>> Enable(TwoFactorCodeRequest request)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (user.TwoFactorEnabled)
        {
            return AlreadyEnabled();
        }

        if (await RejectCodeAsync(user, request.Code) is { } rejected)
        {
            return rejected;
        }

        var enabled = await userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enabled.Succeeded)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Не удалось включить второй фактор.");
        }

        var codes = await TwoFactor.NewRecoveryCodesAsync(userManager, user);
        await signInManager.SignInWithClaimsAsync(
            user, isPersistent: false, [new Claim(AuthClaims.AuthenticationMethod, AuthClaims.MultiFactor)]);
        LogEnabled(logger, user.Id);
        return new RecoveryCodesResponse(codes);
    }

    /// <summary>Сколько кодов восстановления осталось.</summary>
    [HttpGet("two-factor")]
    [ProducesResponseType<TwoFactorStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TwoFactorStatusResponse>> Status()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        return new TwoFactorStatusResponse(await userManager.CountRecoveryCodesAsync(user));
    }

    /// <summary>Новые коды восстановления (старые перестают действовать) — только с текущим кодом из приложения.</summary>
    [HttpPost("two-factor/recovery-codes")]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked)]
    public async Task<ActionResult<RecoveryCodesResponse>> RegenerateRecoveryCodes(TwoFactorCodeRequest request)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (await RejectCodeAsync(user, request.Code) is { } rejected)
        {
            return rejected;
        }

        var codes = await TwoFactor.NewRecoveryCodesAsync(userManager, user);
        LogRecoveryCodesRegenerated(logger, user.Id);
        return new RecoveryCodesResponse(codes);
    }

    private async Task<ObjectResult?> RejectCodeAsync(AppUser user, string code)
    {
        if (await userManager.IsLockedOutAsync(user))
        {
            return LockedOutProblem();
        }

        if (await TwoFactor.VerifyAuthenticatorCodeAsync(userManager, user, code))
        {
            return null;
        }

        return await TwoFactor.RegisterFailureAsync(userManager, user) ? LockedOutProblem() : WrongCode();
    }

    private ActionResult<LoginResponse> SignInOutcome(Microsoft.AspNetCore.Identity.SignInResult result, AppUser user, string method)
    {
        if (result.Succeeded)
        {
            LogSignedIn(logger, user.Id, method);
            return new LoginResponse(LoginNextStep.Done);
        }

        if (result.IsLockedOut)
        {
            LogLockedOut(logger, user.Id);
            return LockedOutProblem();
        }

        LogWrongCode(logger, user.Id, method);
        return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Неверный код.");
    }

    private ObjectResult LockedOutProblem() =>
        Problem(
            statusCode: StatusCodes.Status423Locked,
            title: $"Слишком много неудачных попыток. Вход временно заблокирован на {AuthSetup.LockoutDuration.TotalMinutes:0} минут.");

    private ObjectResult StepExpired() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Время на ввод кода истекло. Войдите заново.");

    private ObjectResult WrongCode() =>
        Problem(statusCode: StatusCodes.Status400BadRequest, title: "Неверный код. Проверьте время на телефоне и введите новый код.");

    private ObjectResult AlreadyEnabled() =>
        Problem(statusCode: StatusCodes.Status409Conflict, title: "Второй фактор уже подключён.");

    [LoggerMessage(LogLevel.Information, "Вход выполнен ({Method}): пользователь {UserId}")]
    private static partial void LogSignedIn(ILogger logger, Guid userId, string method);

    [LoggerMessage(LogLevel.Warning, "Неверный {Method} при входе: пользователь {UserId}")]
    private static partial void LogWrongCode(ILogger logger, Guid userId, string method);

    [LoggerMessage(LogLevel.Warning, "Вход временно заблокирован после серии неудач: пользователь {UserId}")]
    private static partial void LogLockedOut(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Information, "Второй фактор подключён: пользователь {UserId}")]
    private static partial void LogEnabled(ILogger logger, Guid userId);

    [LoggerMessage(LogLevel.Information, "Выданы новые коды восстановления: пользователь {UserId}")]
    private static partial void LogRecoveryCodesRegenerated(ILogger logger, Guid userId);
}
