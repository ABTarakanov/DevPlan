using System.Net;
using DevPlan.Api.Auth;
using DevPlan.IntegrationTests.Infrastructure;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Auth;

/// <summary>Вход: пароль, подключение второго фактора, полный вход по коду.</summary>
public sealed class AuthFlowTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Password_without_second_factor_opens_setup_only_session()
    {
        await Factory.SetTwoFactorRequiredAsync(true);
        await Factory.CreateUserAsync("admin");
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("admin");

        AssertStatus(HttpStatusCode.OK, login);
        Assert.Equal("TwoFactorSetup", (await login.JsonAsync()).GetProperty("Next").GetString());

        using var me = await browser.GetApiAsync("/api/v1/auth/me");
        AssertStatus(HttpStatusCode.OK, me);
        var body = await me.JsonAsync();
        Assert.Equal("admin", body.GetProperty("UserName").GetString());
        Assert.Equal("Admin", body.GetProperty("Role").GetString());
        Assert.False(body.GetProperty("TwoFactorEnabled").GetBoolean());
        Assert.False(body.GetProperty("FullAccess").GetBoolean());
    }

    [Fact]
    public async Task Session_cookie_is_http_only_secure_and_strict()
    {
        await Factory.CreateUserAsync("admin");
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("admin");

        var cookie = Assert.Single(login.SetCookies("__Host-devplan_session"));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Wrong_password_is_rejected_without_session()
    {
        await Factory.CreateUserAsync("admin");
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("admin", "wrong-password-123");

        AssertStatus(HttpStatusCode.Unauthorized, login);
        Assert.Equal("Неверный логин или пароль.", (await login.JsonAsync()).GetProperty("title").GetString());
        Assert.Empty(login.SetCookies("__Host-devplan_session"));
    }

    [Fact]
    public async Task Setup_enables_second_factor_and_full_access()
    {
        await Factory.SetTwoFactorRequiredAsync(true);
        await Factory.CreateUserAsync("admin");
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("admin");
        AssertStatus(HttpStatusCode.OK, login);

        using var setup = await browser.PostApiAsync("/api/v1/auth/two-factor/setup");
        AssertStatus(HttpStatusCode.OK, setup);
        var setupBody = await setup.JsonAsync();
        var sharedKey = setupBody.GetProperty("SharedKey").GetString();
        Assert.False(string.IsNullOrWhiteSpace(sharedKey));

        var key = Totp.FromBase32(sharedKey!);
        Assert.NotNull(key);
        var code = Totp.Code(key, Totp.TimeStep(Factory.Clock.GetUtcNow()));

        using var enable = await browser.PostApiAsync("/api/v1/auth/two-factor/enable", new { Code = code });
        AssertStatus(HttpStatusCode.OK, enable);
        Assert.Equal(10, (await enable.JsonAsync()).GetProperty("RecoveryCodes").GetArrayLength());

        using var me = await browser.GetApiAsync("/api/v1/auth/me");
        AssertStatus(HttpStatusCode.OK, me);
        var body = await me.JsonAsync();
        Assert.True(body.GetProperty("TwoFactorEnabled").GetBoolean());
        Assert.True(body.GetProperty("FullAccess").GetBoolean());
    }

    [Fact]
    public async Task Login_with_enabled_two_factor_requires_code()
    {
        await Factory.SetTwoFactorRequiredAsync(true);
        await Factory.CreateUserWithTwoFactorAsync("admin");
        using var browser = Factory.CreateBrowser();

        using var login = await browser.LoginAsync("admin");
        AssertStatus(HttpStatusCode.OK, login);
        Assert.Equal("TwoFactorCode", (await login.JsonAsync()).GetProperty("Next").GetString());

        using var code = await browser.PostApiAsync(
            "/api/v1/auth/login/two-factor", new { Code = await Factory.NextCodeAsync("admin") });
        AssertStatus(HttpStatusCode.OK, code);
        Assert.Equal("Done", (await code.JsonAsync()).GetProperty("Next").GetString());

        using var me = await browser.GetApiAsync("/api/v1/auth/me");
        AssertStatus(HttpStatusCode.OK, me);
        Assert.True((await me.JsonAsync()).GetProperty("FullAccess").GetBoolean());
    }

    [Fact]
    public async Task Logout_closes_session()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        using var browser = Factory.CreateBrowser();
        await browser.SignInWithTwoFactorAsync(Factory, "admin");

        using var logout = await browser.PostApiAsync("/api/v1/auth/logout");
        AssertStatus(HttpStatusCode.NoContent, logout);

        using var me = await browser.GetApiAsync("/api/v1/auth/me");
        AssertStatus(HttpStatusCode.Unauthorized, me);
    }
}
