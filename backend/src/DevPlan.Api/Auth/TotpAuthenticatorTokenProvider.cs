using System.Globalization;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace DevPlan.Api.Auth;

/// <summary>
/// Проверка кода приложения-аутентификатора вместо штатной Identity: окно ±1 шаг и запрет повторного
/// использования кода — шаг принятого кода запоминается, код того же или более раннего шага отклоняется.
/// </summary>
internal sealed class TotpAuthenticatorTokenProvider(TimeProvider clock) : IUserTwoFactorTokenProvider<AppUser>
{
    /// <summary>Имя в <c>user_tokens.login_provider</c> для служебных значений входа.</summary>
    public const string LoginProvider = "[DevPlan]";

    public const string LastUsedStepName = "LastTotpStep";

    public async Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<AppUser> manager, AppUser user) =>
        !string.IsNullOrWhiteSpace(await manager.GetAuthenticatorKeyAsync(user));

    /// <summary>Код показывает приложение на телефоне, сервер его не генерирует.</summary>
    public Task<string> GenerateAsync(string purpose, UserManager<AppUser> manager, AppUser user) =>
        Task.FromResult(string.Empty);

    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<AppUser> manager, AppUser user)
    {
        var keyText = await manager.GetAuthenticatorKeyAsync(user);
        var key = string.IsNullOrWhiteSpace(keyText) ? null : Totp.FromBase32(keyText);
        if (key is null || key.Length == 0)
        {
            return false;
        }

        var lastText = await manager.GetAuthenticationTokenAsync(user, LoginProvider, LastUsedStepName);
        long? lastUsed = long.TryParse(lastText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

        var step = Totp.Match(key, Normalize(token), clock.GetUtcNow(), lastUsed);
        if (step is null)
        {
            return false;
        }

        var saved = await manager.SetAuthenticationTokenAsync(
            user, LoginProvider, LastUsedStepName, step.Value.ToString(CultureInfo.InvariantCulture));
        return saved.Succeeded;
    }

    /// <summary>Код можно ввести с пробелом или дефисом посередине («123 456»).</summary>
    public static string Normalize(string code) =>
        new([.. code.Where(c => !char.IsWhiteSpace(c) && c != '-')]);
}
