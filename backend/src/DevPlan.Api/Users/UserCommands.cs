using DevPlan.Api.Auth;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace DevPlan.Api.Users;

/// <summary>
/// Консольные команды администратора: <c>users create-admin</c> — создать администратора,
/// <c>users reset-2fa &lt;логин&gt;</c> — сбросить второй фактор. Пароль вводится в консоли без отображения.
/// Запуск на стенде: <c>docker compose exec api dotnet DevPlan.Api.dll users create-admin</c>.
/// </summary>
internal static class UserCommands
{
    public const string Command = "users";

    public static bool IsCommand(string[] args) => args is [Command, ..];

    public static async Task<int> RunAsync(IServiceProvider services, string[] args, IConsoleIo io)
    {
        await using var scope = services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        return args switch
        {
            [Command, "create-admin"] => await CreateAdminAsync(userManager, io),
            [Command, "reset-2fa", var userName] => await ResetTwoFactorAsync(userManager, userName, io),
            _ => Usage(io),
        };
    }

    private static async Task<int> ResetTwoFactorAsync(UserManager<AppUser> userManager, string userName, IConsoleIo io)
    {
        var user = await userManager.FindByNameAsync(userName);
        if (user is null)
        {
            return Fail(io, $"Пользователь «{userName}» не найден.");
        }

        var result = await TwoFactor.ResetAsync(userManager, user);
        if (!result.Succeeded)
        {
            return Fail(io, Describe(result));
        }

        io.WriteLine(
            $"Второй фактор пользователя «{userName}» сброшен, все его сессии закрыты. При следующем входе система " +
            "попросит заново подключить приложение-аутентификатор.");
        return 0;
    }

    private static async Task<int> CreateAdminAsync(UserManager<AppUser> userManager, IConsoleIo io)
    {
        var userName = Ask(io, "Логин (латиница, цифры, . - _): ");
        if (userName is null)
        {
            return Fail(io, "Логин не задан.");
        }

        if (await userManager.FindByNameAsync(userName) is not null)
        {
            return Fail(io, $"Логин «{userName}» уже занят.");
        }

        var displayName = Ask(io, "Имя для интерфейса (например, Иванов И. И.): ");
        if (displayName is null)
        {
            return Fail(io, "Имя не задано.");
        }

        if (displayName.Length > AppUser.DisplayNameMaxLength)
        {
            return Fail(io, $"Имя длиннее {AppUser.DisplayNameMaxLength} символов.");
        }

        io.Write("Пароль: ");
        var password = io.ReadSecret();
        io.Write("Повторите пароль: ");
        var repeat = io.ReadSecret();
        if (string.IsNullOrEmpty(password) || !string.Equals(password, repeat, StringComparison.Ordinal))
        {
            return Fail(io, "Пароли не совпадают.");
        }

        var user = new AppUser
        {
            UserName = userName,
            DisplayName = displayName,
            OrganizationId = Organization.DefaultId,
            TimeZone = "Europe/Moscow",
            LockoutEnabled = true,
        };
        var created = await userManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return Fail(io, Describe(created));
        }

        var role = await userManager.AddToRoleAsync(user, AccessRoles.Admin);
        if (!role.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return Fail(io, Describe(role));
        }

        io.WriteLine($"Администратор «{userName}» создан. При первом входе система попросит подключить второй фактор.");
        return 0;
    }

    private static string? Ask(IConsoleIo io, string prompt)
    {
        io.Write(prompt);
        var value = io.ReadLine()?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static string Describe(IdentityResult result) =>
        string.Join(Environment.NewLine, result.Errors.Select(e => e.Description));

    private static int Fail(IConsoleIo io, string message)
    {
        io.Error(message);
        return 1;
    }

    private static int Usage(IConsoleIo io)
    {
        io.Error("""
            Команды:
              users create-admin          — создать администратора (логин, имя и пароль спросит консоль)
              users reset-2fa <логин>     — сбросить второй фактор пользователя
            """);
        return 2;
    }
}

/// <summary>Ввод и вывод консольных команд — отдельно, чтобы команды проверялись тестами.</summary>
internal interface IConsoleIo
{
    string? ReadLine();

    /// <summary>Строка без отображения вводимых символов.</summary>
    string? ReadSecret();

    void Write(string text);

    void WriteLine(string text);

    void Error(string text);
}

/// <summary>Настоящая консоль. Если ввод перенаправлен, пароль читается обычной строкой.</summary>
internal sealed class SystemConsoleIo : IConsoleIo
{
    public string? ReadLine() => Console.ReadLine();

    public string? ReadSecret()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine();
        }

        var buffer = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return buffer.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                {
                    buffer.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                buffer.Append(key.KeyChar);
            }
        }
    }

    public void Write(string text) => Console.Write(text);

    public void WriteLine(string text) => Console.WriteLine(text);

    public void Error(string text) => Console.Error.WriteLine(text);
}
