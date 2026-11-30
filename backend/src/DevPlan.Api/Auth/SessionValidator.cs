using System.Security.Claims;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Auth;

/// <summary>
/// Проверка cookie на каждом запросе: пользователь есть, не заблокирован, метка безопасности совпадает.
/// Выход, смена пароля, сброс второго фактора и блокировка меняют метку — старые сессии закрываются.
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

        if (user is null || stamp is null || !string.Equals(user.SecurityStamp, stamp, StringComparison.Ordinal) || user.IsBlocked)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    }
}
