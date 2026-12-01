using System.Net;
using DevPlan.Api.Security;
using DevPlan.Domain.Security;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Auth;

/// <summary>Консольная команда <c>security two-factor on|off</c>.</summary>
public sealed class SecurityCommandsTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Off_turns_factor_off_and_writes_console_entry_to_history()
    {
        await Factory.SetTwoFactorRequiredAsync(true);
        var io = new FakeConsoleIo();

        var exitCode = await SecurityCommands.RunAsync(Factory.Services, ["security", "two-factor", "off"], io);

        Assert.Equal(0, exitCode);
        Assert.Contains("выключен", io.Output.ToString(), StringComparison.Ordinal);
        var change = Assert.Single(await Factory.WithDatabaseAsync(db => db.Set<SecuritySettingChange>().ToListAsync(Ct)));
        Assert.Null(change.ChangedBy);
        Assert.Equal(SecuritySettingSource.Console, change.Source);
        Assert.True(change.FromValue);
        Assert.False(change.ToValue);

        // Действует сразу, без перезапуска API: вход по паролю даёт полный доступ.
        await Factory.CreateUserWithTwoFactorAsync("admin");
        using var browser = Factory.CreateBrowser();
        using var login = await browser.LoginAsync("admin");
        Assert.Equal("Done", (await login.JsonAsync()).GetProperty("Next").GetString());
        using var data = await browser.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, data);
    }

    [Fact]
    public async Task On_after_off_restores_code_step_and_repeat_is_not_logged_twice()
    {
        await Factory.SetTwoFactorRequiredAsync(true);
        await SecurityCommands.RunAsync(Factory.Services, ["security", "two-factor", "off"], new FakeConsoleIo());
        var on = new FakeConsoleIo();
        var again = new FakeConsoleIo();

        Assert.Equal(0, await SecurityCommands.RunAsync(Factory.Services, ["security", "two-factor", "on"], on));
        Assert.Equal(0, await SecurityCommands.RunAsync(Factory.Services, ["security", "two-factor", "on"], again));

        Assert.Contains("включён", on.Output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Без изменений", again.Output.ToString(), StringComparison.Ordinal);
        Assert.Equal(2, await Factory.WithDatabaseAsync(db => db.Set<SecuritySettingChange>().CountAsync(Ct)));
        await Factory.CreateUserWithTwoFactorAsync("admin");
        using var browser = Factory.CreateBrowser();
        using var login = await browser.LoginAsync("admin");
        Assert.Equal("TwoFactorCode", (await login.JsonAsync()).GetProperty("Next").GetString());
    }

    [Fact]
    public async Task Show_and_unknown_arguments()
    {
        var show = new FakeConsoleIo();
        var wrong = new FakeConsoleIo();

        Assert.Equal(0, await SecurityCommands.RunAsync(Factory.Services, ["security", "two-factor"], show));
        Assert.Equal(2, await SecurityCommands.RunAsync(Factory.Services, ["security", "two-factor", "maybe"], wrong));

        Assert.Contains("выключен", show.Output.ToString(), StringComparison.Ordinal);
        Assert.Contains("security two-factor off", wrong.Errors.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, await Factory.WithDatabaseAsync(db => db.Set<SecuritySettingChange>().CountAsync(Ct)));
    }
}
