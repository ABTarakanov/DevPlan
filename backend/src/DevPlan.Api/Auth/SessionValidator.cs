using System.Security.Claims;
using DevPlan.Api.Security;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Auth;

/// <summary>
/// Проверка cookie на каждом запросе: пользователь есть, не заблокирован, метка безопасности совпадает.
/// Выход, смена пароля, сброс второго фактора и блокировка меняют метку — старые сессии закрываются. Сессия без второго
/// фактора (<c>amr=pwd</c>), выданная до того, как администратор включил второй фактор, закрывается
/// (<see cref="SecuritySettingsStore.IsPasswordSessionValidAsync"/>).
/// </summary>
internal static class SessionValidator
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var services = context.HttpContext.RequestServices;
        var userManager = services.GetRequiredService<UserManager<AppUser>>();
        var identityOptions = services.GetRequiredService<IOptions<IdentityOptions>>().Value;

        var user = context.Principal is null ? null : await userManager.GetUserAsync(context.Principal);
        var stamp = context.Principal?.FindFirstValue(identityOptions.ClaimsIdentity.SecurityStampClaimType);

        var valid = user is not null && stamp is not null
            && string.Equals(user.SecurityStamp, stamp, StringComparison.Ordinal) && !user.IsBlocked;
        if (valid && context.Principal!.HasClaim(AuthClaims.AuthenticationMethod, AuthClaims.Password))
        {
            var settings = services.GetRequiredService<SecuritySettingsStore>();
            valid = await settings.IsPasswordSessionValidAsync(context.Properties.IssuedUtc, context.HttpContext.RequestAborted);
        }

        if (!valid)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    }
}
