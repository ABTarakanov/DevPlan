using DevPlan.Api.Users;
using DevPlan.Domain.Security;

namespace DevPlan.Api.Security;

/// <summary>
/// Консольная команда настроек доступа: <c>security two-factor on|off</c> — включить или выключить второй фактор при
/// входе для всех; <c>security two-factor</c> — показать. Нужна для отладки и на случай, когда администратор потерял
/// телефон и коды восстановления: <c>docker compose exec api dotnet DevPlan.Api.dll security two-factor off</c>.
/// Смена пишется в историю с источником «консоль» (пользователя у команды нет).
/// </summary>
internal static class SecurityCommands
{
    public const string Command = "security";

    public static bool IsCommand(string[] args) => args is [Command, ..];

    public static async Task<int> RunAsync(IServiceProvider services, string[] args, IConsoleIo io)
    {
        await using var scope = services.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<SecuritySettingsStore>();

        return args switch
        {
            [Command, "two-factor"] => await ShowAsync(settings, io),
            [Command, "two-factor", "on"] => await SetAsync(settings, required: true, io),
            [Command, "two-factor", "off"] => await SetAsync(settings, required: false, io),
            _ => Usage(io),
        };
    }

    private static async Task<int> ShowAsync(SecuritySettingsStore settings, IConsoleIo io)
    {
        io.WriteLine(Describe(await settings.IsTwoFactorRequiredAsync(CancellationToken.None)));
        return 0;
    }

    private static async Task<int> SetAsync(SecuritySettingsStore settings, bool required, IConsoleIo io)
    {
        var changed = await settings.SetTwoFactorRequiredAsync(required, changedBy: null, SecuritySettingSource.Console, CancellationToken.None);
        io.WriteLine(changed ? Describe(required) : $"Без изменений. {Describe(required)}");
        if (changed && required)
        {
            io.WriteLine("Кто вошёл без кода, должен войти заново с кодом или подключить приложение.");
        }

        return 0;
    }

    private static string Describe(bool required) =>
        required
            ? "Второй фактор при входе включён: нужен пароль и код из приложения."
            : "Второй фактор при входе выключен: вход только по логину и паролю. Не оставляйте так в рабочей системе.";

    private static int Usage(IConsoleIo io)
    {
        io.Error("""
            Команды:
              security two-factor         — показать, включён ли второй фактор при входе
              security two-factor on      — включить второй фактор для всех
              security two-factor off     — выключить: вход только по логину и паролю (для отладки)
            """);
        return 2;
    }
}
