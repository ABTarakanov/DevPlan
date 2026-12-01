using DevPlan.Api.Users;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Ingest;

/// <summary>
/// Консольные команды агентов: <c>agents enrollment &lt;логин&gt;</c> — код регистрации,
/// <c>agents list</c> — список, <c>agents revoke &lt;id&gt;</c> — отзыв. Нужны для установки без входа в веб.
/// </summary>
internal static class AgentCommands
{
    public const string Command = "agents";

    public static bool IsCommand(string[] args) => args is [Command, ..];

    public static async Task<int> RunAsync(IServiceProvider services, string[] args, IConsoleIo io)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DevPlanDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var tokens = scope.ServiceProvider.GetRequiredService<AgentTokenService>();
        return args switch
        {
            [Command, "enrollment", var userName] => await EnrollmentAsync(users, tokens, userName, io),
            [Command, "list"] => await ListAsync(db, io),
            [Command, "revoke", var agentId] => await RevokeAsync(tokens, agentId, io),
            _ => Usage(io),
        };
    }

    private static async Task<int> EnrollmentAsync(
        UserManager<AppUser> users, AgentTokenService tokens, string userName, IConsoleIo io)
    {
        var user = await users.FindByNameAsync(userName);
        if (user is null)
        {
            io.Error($"Пользователь «{userName}» не найден.");
            return 1;
        }

        var (code, expiresAt) = await tokens.CreateEnrollmentCodeAsync(user.Id, CancellationToken.None);
        io.WriteLine($"Код регистрации для «{userName}» (до {expiresAt:dd.MM.yyyy HH:mm} UTC):");
        io.WriteLine(code);
        io.WriteLine("На компьютере разработчика: dotnet run --project agent/src/DevPlan.Agent -- enroll --code <код>");
        return 0;
    }

    private static async Task<int> ListAsync(DevPlanDbContext db, IConsoleIo io)
    {
        var agents = await db.Agents
            .OrderByDescending(a => a.LastSeenAt)
            .Take(50)
            .ToListAsync();
        if (agents.Count == 0)
        {
            io.WriteLine("Агентов нет.");
            return 0;
        }

        foreach (var agent in agents)
        {
            io.WriteLine(
                $"{agent.Id} | {agent.Name} | {agent.Version} | {agent.Status} | " +
                $"last seen {agent.LastSeenAt:O} | {agent.LastStatus}");
        }

        return 0;
    }

    private static async Task<int> RevokeAsync(AgentTokenService tokens, string agentId, IConsoleIo io)
    {
        if (!Guid.TryParse(agentId, out var id))
        {
            io.Error("Идентификатор агента должен быть GUID.");
            return 1;
        }

        return await tokens.RevokeAgentAsync(id, actorId: null, CancellationToken.None)
            ? 0
            : Fail(io, "Агент не найден.");
    }

    private static int Fail(IConsoleIo io, string message)
    {
        io.Error(message);
        return 1;
    }

    private static int Usage(IConsoleIo io)
    {
        io.Error("""
            Команды:
              agents enrollment <логин> — выдать одноразовый код регистрации
              agents list               — последние агенты
              agents revoke <id>        — отозвать агента
            """);
        return 2;
    }
}
