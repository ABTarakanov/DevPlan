using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DevPlan.Api.Auth;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Security;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DevPlan.IntegrationTests.Infrastructure;

/// <summary>Пользователи и клиенты API для тестов входа: свой «браузер» (cookie) на каждого клиента.</summary>
public static class AuthTestKit
{
    public const string Password = "test-password-12345";

    /// <summary>Клиент с cookie. Адрес https — иначе клиент не отправит cookie <c>Secure</c> обратно.</summary>
    public static HttpClient CreateBrowser(this ApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false,
        });

    public static async Task<AppUser> CreateUserAsync(
        this ApiFactory factory, string userName, string role = AccessRoles.Admin, string password = Password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser
        {
            UserName = userName,
            DisplayName = $"Тест {userName}",
            OrganizationId = Organization.DefaultId,
            TimeZone = "Europe/Moscow",
            LockoutEnabled = true,
        };
        AssertSucceeded(await userManager.CreateAsync(user, password));
        AssertSucceeded(await userManager.AddToRoleAsync(user, role));
        return user;
    }

    public static async Task<T> WithUserManagerAsync<T>(this ApiFactory factory, Func<UserManager<AppUser>, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>());
    }

    /// <summary>Пользователь с подключённым вторым фактором; возвращает и коды восстановления.</summary>
    public static async Task<(AppUser User, IReadOnlyList<string> RecoveryCodes)> CreateUserWithTwoFactorAsync(
        this ApiFactory factory, string userName, string role = AccessRoles.Admin)
    {
        var user = await factory.CreateUserAsync(userName, role);
        var codes = await factory.WithUserManagerAsync(async users =>
        {
            var stored = (await users.FindByIdAsync(user.Id.ToString()))!;
            AssertSucceeded(await users.ResetAuthenticatorKeyAsync(stored));
            AssertSucceeded(await users.SetTwoFactorEnabledAsync(stored, true));
            return (IReadOnlyList<string>)[.. (await users.GenerateNewTwoFactorRecoveryCodesAsync(stored, 10))!];
        });
        return (user, codes);
    }

    /// <summary>Код приложения-аутентификатора для следующего шага времени (часы API сдвигаются на 30 секунд).</summary>
    public static async Task<string> NextCodeAsync(this ApiFactory factory, string userName)
    {
        factory.Clock.Advance(TimeSpan.FromSeconds(Totp.StepSeconds));
        return await factory.CurrentCodeAsync(userName);
    }

    public static async Task<string> CurrentCodeAsync(this ApiFactory factory, string userName, int stepShift = 0)
    {
        var key = await factory.WithUserManagerAsync(async users =>
            await users.GetAuthenticatorKeyAsync((await users.FindByNameAsync(userName))!));
        Assert.NotNull(key);
        return Totp.Code(Totp.FromBase32(key)!, Totp.TimeStep(factory.Clock.GetUtcNow()) + stepShift);
    }

    /// <summary>Настройка второго фактора напрямую, без истории: подготовка теста.</summary>
    public static async Task SetTwoFactorRequiredAsync(this ApiFactory factory, bool required)
    {
        await factory.WithDatabaseAsync(async db =>
        {
            var setting = await db.Set<SecuritySetting>()
                .SingleOrDefaultAsync(s => s.Id == SecuritySetting.SingletonId);
            if (setting is null)
            {
                setting = new SecuritySetting
                {
                    Id = SecuritySetting.SingletonId,
                    TwoFactorRequired = required,
                    UpdatedAt = factory.Clock.GetUtcNow(),
                };
                db.Add(setting);
            }
            else
            {
                setting.TwoFactorRequired = required;
                setting.UpdatedAt = factory.Clock.GetUtcNow();
            }

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            return true;
        });
    }

    /// <summary>Полный вход: пароль и код приложения. Если второй фактор выключен — хватает пароля.</summary>
    public static async Task SignInWithTwoFactorAsync(this HttpClient browser, ApiFactory factory, string userName)
    {
        using var login = await browser.LoginAsync(userName);
        AssertStatus(HttpStatusCode.OK, login);
        var next = (await login.JsonAsync()).GetProperty("Next").GetString();
        if (next == "Done")
        {
            return;
        }

        Assert.Equal("TwoFactorCode", next);
        using var code = await browser.PostApiAsync("/api/v1/auth/login/two-factor", new { Code = await factory.NextCodeAsync(userName) });
        AssertStatus(HttpStatusCode.OK, code);
        Assert.Equal("Done", (await code.JsonAsync()).GetProperty("Next").GetString());
    }

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string userName, string password = Password) =>
        client.PostAsJsonAsync(
            new Uri("/api/v1/auth/login", UriKind.Relative),
            new { UserName = userName, Password = password },
            TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> PostApiAsync(this HttpClient client, string path, object? body = null) =>
        client.PostAsJsonAsync(new Uri(path, UriKind.Relative), body ?? new { }, TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> GetApiAsync(this HttpClient client, string path) =>
        client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return JsonDocument.Parse(text).RootElement;
    }

    public static IReadOnlyList<string> SetCookies(this HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Where(v => v.StartsWith(name + "=", StringComparison.Ordinal) && !v.StartsWith(name + "=;", StringComparison.Ordinal)).ToList()
            : [];

    public static void AssertStatus(HttpStatusCode expected, HttpResponseMessage response) =>
        Assert.True(
            response.StatusCode == expected,
            $"Ожидался {(int)expected} {expected}, получен {(int)response.StatusCode} {response.StatusCode}: " +
            response.Content.ReadAsStringAsync().GetAwaiter().GetResult());

    private static void AssertSucceeded(IdentityResult result) =>
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
}
