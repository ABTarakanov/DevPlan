using System.Net;
using System.Net.Http.Json;
using DevPlan.Domain.Security;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Auth;

/// <summary>
/// Второй фактор в настройках: выключен — вход по паролю даёт полный доступ; включён — как раньше; обратное включение
/// закрывает сессии без второго фактора; менять — только администратор, с историей.
/// </summary>
public sealed class SecuritySettingsTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string SettingsPath = "/api/v1/settings/security";

    [Fact]
    public async Task Password_login_gives_full_access_when_two_factor_is_off()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        await Factory.CreateUserAsync("developer", AccessRoles.Developer);
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("developer");

        AssertStatus(HttpStatusCode.OK, login);
        Assert.Equal("Done", (await login.JsonAsync()).GetProperty("Next").GetString());
        Assert.Empty(login.SetCookies("__Host-devplan_2fa"));
        using var data = await browser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, data);
        using var me = await browser.GetApiAsync("/api/v1/auth/me");
        var body = await me.JsonAsync();
        Assert.True(body.GetProperty("FullAccess").GetBoolean());
        Assert.False(body.GetProperty("TwoFactorRequired").GetBoolean());
    }

    [Fact]
    public async Task User_with_connected_factor_logs_in_by_password_and_keeps_key_and_codes_when_off()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        var keyBefore = await AuthenticatorKeyAsync("admin");
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("admin");

        Assert.Equal("Done", (await login.JsonAsync()).GetProperty("Next").GetString());
        Assert.Empty(login.SetCookies("__Host-devplan_2fa"));
        using var data = await browser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, data);
        var (enabled, codesLeft) = await Factory.WithUserManagerAsync(async users =>
        {
            var user = (await users.FindByNameAsync("admin"))!;
            return (user.TwoFactorEnabled, await users.CountRecoveryCodesAsync(user));
        });
        Assert.True(enabled);
        Assert.Equal(10, codesLeft);
        Assert.Equal(keyBefore, await AuthenticatorKeyAsync("admin"));
    }

    [Fact]
    public async Task Wrong_password_still_counts_failures_and_locks_when_off()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        await Factory.CreateUserAsync("developer", AccessRoles.Developer);
        using var browser = Factory.CreateBrowser();

        for (var i = 0; i < 4; i++)
        {
            using var wrong = await browser.LoginAsync("developer", "wrong-password-123");
            AssertStatus(HttpStatusCode.Unauthorized, wrong);
        }

        using var fifth = await browser.LoginAsync("developer", "wrong-password-123");
        AssertStatus(HttpStatusCode.Locked, fifth);
        using var correct = await browser.LoginAsync("developer");
        AssertStatus(HttpStatusCode.Locked, correct);
    }

    [Fact]
    public async Task Blocked_user_cannot_log_in_when_off()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        var developer = await Factory.CreateUserAsync("developer", AccessRoles.Developer);
        await Factory.WithDatabaseAsync(async db =>
            await db.Users.Where(u => u.Id == developer.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsBlocked, true), Ct));
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("developer");

        AssertStatus(HttpStatusCode.Locked, login);
        using var data = await browser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.Unauthorized, data);
    }

    [Fact]
    public async Task Default_is_on_and_login_behaves_as_before()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        await Factory.CreateUserAsync("developer", AccessRoles.Developer);
        using var withFactor = Factory.CreateBrowser();
        using var withoutFactor = Factory.CreateBrowser();

        using var codeStep = await withFactor.LoginAsync("admin");
        using var setupStep = await withoutFactor.LoginAsync("developer");

        Assert.Equal("TwoFactorCode", (await codeStep.JsonAsync()).GetProperty("Next").GetString());
        Assert.Equal("TwoFactorSetup", (await setupStep.JsonAsync()).GetProperty("Next").GetString());
        using var data = await withoutFactor.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.Forbidden, data);
        using var settings = await withoutFactor.GetApiAsync(SettingsPath);
        AssertStatus(HttpStatusCode.Forbidden, settings);
        using var me = await withoutFactor.GetApiAsync("/api/v1/auth/me");
        var body = await me.JsonAsync();
        Assert.False(body.GetProperty("FullAccess").GetBoolean());
        Assert.True(body.GetProperty("TwoFactorRequired").GetBoolean());
    }

    [Fact]
    public async Task Turning_factor_back_on_closes_password_only_sessions()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        await Factory.CreateUserAsync("developer", AccessRoles.Developer);
        using var developerBrowser = Factory.CreateBrowser();
        using var login = await developerBrowser.LoginAsync("developer");
        using var before = await developerBrowser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, before);

        await SetTwoFactorAsync(admin, required: true);

        using var after = await developerBrowser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.Unauthorized, after);
        using var me = await developerBrowser.GetApiAsync("/api/v1/auth/me");
        AssertStatus(HttpStatusCode.Unauthorized, me);
        using var adminData = await admin.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, adminData);
    }

    [Fact]
    public async Task Password_only_session_stays_closed_after_factor_is_turned_off_again()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        await Factory.CreateUserAsync("developer", AccessRoles.Developer);
        using var developerBrowser = Factory.CreateBrowser();
        using var login = await developerBrowser.LoginAsync("developer");
        using var before = await developerBrowser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, before);

        // Включили и снова выключили, а с сессии в это время запросов не было: cookie у неё прежняя.
        Factory.Clock.Advance(TimeSpan.FromSeconds(2));
        await SetTwoFactorAsync(admin, required: true);
        Factory.Clock.Advance(TimeSpan.FromSeconds(2));
        await SetTwoFactorAsync(admin, required: false);

        using var after = await developerBrowser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.Unauthorized, after);

        // Новый вход по паролю после выключения — работает.
        Factory.Clock.Advance(TimeSpan.FromSeconds(2));
        using var fresh = Factory.CreateBrowser();
        using var freshLogin = await fresh.LoginAsync("developer");
        Assert.Equal("Done", (await freshLogin.JsonAsync()).GetProperty("Next").GetString());
        using var freshData = await fresh.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, freshData);
    }

    [Fact]
    public async Task Password_only_admin_session_cannot_change_settings_after_factor_is_back_on()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        using var passwordOnly = Factory.CreateBrowser();
        using var login = await passwordOnly.LoginAsync("admin");
        Assert.Equal("Done", (await login.JsonAsync()).GetProperty("Next").GetString());

        await SetTwoFactorAsync(admin, required: true);

        using var put = await passwordOnly.PutAsJsonAsync(
            new Uri(SettingsPath, UriKind.Relative), new { TwoFactorRequired = false }, Ct);
        AssertStatus(HttpStatusCode.Unauthorized, put);
    }

    [Fact]
    public async Task Only_admin_changes_the_setting()
    {
        await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        using var developer = Factory.CreateBrowser();
        await developer.SignInWithTwoFactorAsync(Factory, "developer");

        using var put = await developer.PutAsJsonAsync(
            new Uri(SettingsPath, UriKind.Relative), new { TwoFactorRequired = false }, Ct);
        using var history = await developer.GetApiAsync(SettingsPath + "/history");

        AssertStatus(HttpStatusCode.Forbidden, put);
        AssertStatus(HttpStatusCode.Forbidden, history);
        Assert.Equal(0, await Factory.WithDatabaseAsync(db => db.Set<SecuritySettingChange>().CountAsync(Ct)));
    }

    [Fact]
    public async Task Change_is_written_to_history_with_who_when_and_values()
    {
        var admin = await SignedInAdminAsync();
        var adminId = await Factory.WithUserManagerAsync(async users => (await users.FindByNameAsync("admin"))!.Id);

        await SetTwoFactorAsync(admin, required: false);
        await SetTwoFactorAsync(admin, required: false);

        var change = Assert.Single(await Factory.WithDatabaseAsync(db => db.Set<SecuritySettingChange>().ToListAsync(Ct)));
        Assert.Equal(adminId, change.ChangedBy);
        Assert.Equal(SecuritySettingSource.Interface, change.Source);
        Assert.True(change.FromValue);
        Assert.False(change.ToValue);
        Assert.True(change.ChangedAt > DateTimeOffset.UtcNow.AddMinutes(-5));

        using var history = await admin.GetApiAsync(SettingsPath + "/history");
        AssertStatus(HttpStatusCode.OK, history);
        var row = Assert.Single((await history.JsonAsync()).EnumerateArray());
        Assert.Equal("Тест admin", row.GetProperty("ChangedByName").GetString());
        Assert.Equal("Interface", row.GetProperty("Source").GetString());
        Assert.False(row.GetProperty("ToValue").GetBoolean());
    }

    [Fact]
    public async Task Admin_can_still_connect_factor_while_it_is_off()
    {
        var admin = await SignedInAdminAsync();
        await SetTwoFactorAsync(admin, required: false);
        await Factory.CreateUserAsync("developer", AccessRoles.Developer);
        using var developer = Factory.CreateBrowser();
        using var login = await developer.LoginAsync("developer");
        Assert.Equal("Done", (await login.JsonAsync()).GetProperty("Next").GetString());

        using var setup = await developer.PostApiAsync("/api/v1/auth/two-factor/setup");
        AssertStatus(HttpStatusCode.OK, setup);
        using var enable = await developer.PostApiAsync(
            "/api/v1/auth/two-factor/enable", new { Code = await Factory.NextCodeAsync("developer") });
        AssertStatus(HttpStatusCode.OK, enable);

        await SetTwoFactorAsync(admin, required: true);
        // Подключил при выключенном — сессия уже со вторым фактором и переживает обратное включение.
        using var data = await developer.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, data);
    }

    private async Task<HttpClient> SignedInAdminAsync()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        return admin;
    }

    private static async Task SetTwoFactorAsync(HttpClient admin, bool required)
    {
        using var put = await admin.PutAsJsonAsync(
            new Uri(SettingsPath, UriKind.Relative), new { TwoFactorRequired = required }, Ct);
        AssertStatus(HttpStatusCode.OK, put);
        Assert.Equal(required, (await put.JsonAsync()).GetProperty("TwoFactorRequired").GetBoolean());
    }

    private Task<string?> AuthenticatorKeyAsync(string userName) =>
        Factory.WithUserManagerAsync(async users => await users.GetAuthenticatorKeyAsync((await users.FindByNameAsync(userName))!));
}
