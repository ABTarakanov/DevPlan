using System.Net;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Auth;

/// <summary>Пользователи: доступ администратора, создание, блокировка.</summary>
public sealed class UsersTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Admin_can_create_user_and_developer_cannot_list_users()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin", AccessRoles.Admin);
        await Factory.CreateUserWithTwoFactorAsync("dev", AccessRoles.Developer);

        using var adminBrowser = Factory.CreateBrowser();
        await adminBrowser.SignInWithTwoFactorAsync(Factory, "admin");

        using var created = await adminBrowser.PostApiAsync("/api/v1/users", new
        {
            UserName = "newdev",
            DisplayName = "Новый разработчик",
            Role = "Developer",
            Password = Password,
        });
        AssertStatus(HttpStatusCode.Created, created);
        Assert.Equal("newdev", (await created.JsonAsync()).GetProperty("UserName").GetString());

        using var list = await adminBrowser.GetApiAsync("/api/v1/users");
        AssertStatus(HttpStatusCode.OK, list);
        Assert.True((await list.JsonAsync()).GetArrayLength() >= 3);

        using var devBrowser = Factory.CreateBrowser();
        await devBrowser.SignInWithTwoFactorAsync(Factory, "dev");
        using var forbidden = await devBrowser.GetApiAsync("/api/v1/users");
        AssertStatus(HttpStatusCode.Forbidden, forbidden);
    }

    [Fact]
    public async Task Blocked_user_loses_session()
    {
        var (dev, _) = await Factory.CreateUserWithTwoFactorAsync("dev", AccessRoles.Developer);
        await Factory.CreateUserWithTwoFactorAsync("admin", AccessRoles.Admin);

        using var devBrowser = Factory.CreateBrowser();
        await devBrowser.SignInWithTwoFactorAsync(Factory, "dev");

        using var adminBrowser = Factory.CreateBrowser();
        await adminBrowser.SignInWithTwoFactorAsync(Factory, "admin");

        using var blocked = await adminBrowser.PostApiAsync($"/api/v1/users/{dev.Id}/block");
        AssertStatus(HttpStatusCode.NoContent, blocked);

        using var me = await devBrowser.GetApiAsync("/api/v1/auth/me");
        AssertStatus(HttpStatusCode.Unauthorized, me);
    }

    [Fact]
    public async Task Admin_cannot_block_self()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin", AccessRoles.Admin);
        using var adminBrowser = Factory.CreateBrowser();
        await adminBrowser.SignInWithTwoFactorAsync(Factory, "admin");

        using var me = await adminBrowser.GetApiAsync("/api/v1/auth/me");
        var id = (await me.JsonAsync()).GetProperty("Id").GetGuid();

        using var blocked = await adminBrowser.PostApiAsync($"/api/v1/users/{id}/block");
        AssertStatus(HttpStatusCode.BadRequest, blocked);
    }
}
