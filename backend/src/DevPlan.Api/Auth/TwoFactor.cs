using System.Text;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace DevPlan.Api.Auth;

/// <summary>Второй фактор: ключ для приложения, коды восстановления, сброс.</summary>
internal static class TwoFactor
{
    public const int RecoveryCodeCount = 10;

    private const string IdentityStoreProvider = "[AspNetUserStore]";

    private const string RecoveryCodesTokenName = "RecoveryCodes";

    /// <summary>
    /// Ключ пользователя; если его ещё нет — создаётся (<c>Created</c>). Создание ключа меняет метку
    /// безопасности — cookie сессии после этого нужно выдать заново.
    /// </summary>
    public static async Task<(string Key, bool Created)> EnsureAuthenticatorKeyAsync(UserManager<AppUser> users, AppUser user)
    {
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (!string.IsNullOrWhiteSpace(key))
        {
            return (key, false);
        }

        await users.ResetAuthenticatorKeyAsync(user);
        key = await users.GetAuthenticatorKeyAsync(user);
        return (key ?? throw new InvalidOperationException("Не удалось создать ключ аутентификатора."), true);
    }

    /// <summary>Ключ для ручного ввода: группы по 4 символа, строчными («abcd efgh …»).</summary>
    public static string FormatKey(string key)
    {
        var result = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
        {
            if (i > 0)
            {
                result.Append(' ');
            }

            result.Append(key.AsSpan(i, Math.Min(4, key.Length - i)));
        }

        return result.ToString().ToLowerInvariant();
    }

    /// <summary>Адрес <c>otpauth://</c> для QR-кода.</summary>
    public static string AuthenticatorUri(string issuer, string userName, string key) =>
        $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(userName)}" +
        $"?secret={key}&issuer={Uri.EscapeDataString(issuer)}&digits={Totp.Digits}&period={Totp.StepSeconds}";

    /// <summary>Проверка кода приложения (окно ±1 шаг, без повторов).</summary>
    public static Task<bool> VerifyAuthenticatorCodeAsync(UserManager<AppUser> users, AppUser user, string code) =>
        users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, TotpAuthenticatorTokenProvider.Normalize(code));

    /// <summary>Неудачная проверка — в общую серию неудач Identity; <c>true</c> — учётная запись заблокирована.</summary>
    public static async Task<bool> RegisterFailureAsync(UserManager<AppUser> users, AppUser user)
    {
        await users.AccessFailedAsync(user);
        return await users.IsLockedOutAsync(user);
    }

    public static async Task<IReadOnlyList<string>> NewRecoveryCodesAsync(UserManager<AppUser> users, AppUser user) =>
        [.. await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? []];

    /// <summary>
    /// Сброс (потерян телефон): фактор выключен, новый ключ, коды восстановления удалены, блокировка снята;
    /// метка безопасности меняется — все сессии пользователя закрываются.
    /// </summary>
    public static async Task<IdentityResult> ResetAsync(UserManager<AppUser> users, AppUser user)
    {
        foreach (var step in new Func<Task<IdentityResult>>[]
        {
            () => users.SetTwoFactorEnabledAsync(user, false),
            () => users.RemoveAuthenticationTokenAsync(user, IdentityStoreProvider, RecoveryCodesTokenName),
            () => users.RemoveAuthenticationTokenAsync(
                user, TotpAuthenticatorTokenProvider.LoginProvider, TotpAuthenticatorTokenProvider.LastUsedStepName),
            () => users.SetLockoutEndDateAsync(user, null),
            () => users.ResetAccessFailedCountAsync(user),
            () => users.ResetAuthenticatorKeyAsync(user),
        })
        {
            var result = await step();
            if (!result.Succeeded)
            {
                return result;
            }
        }

        return IdentityResult.Success;
    }
}
