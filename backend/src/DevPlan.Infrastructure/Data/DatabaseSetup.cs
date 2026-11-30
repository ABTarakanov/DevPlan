using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DevPlan.Infrastructure.Data;

/// <summary>Подключение базы: Npgsql + <c>snake_case</c> для таблиц и столбцов.</summary>
public static class DatabaseSetup
{
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options.UseNpgsql(dataSource).UseSnakeCaseNamingConvention();

    public static IServiceCollection AddDevPlanDatabase(this IServiceCollection services, string connectionString)
    {
        services.AddNpgsqlDataSource(connectionString);
        services.AddDbContext<DevPlanDbContext>((provider, options) =>
            Configure(options, provider.GetRequiredService<NpgsqlDataSource>()));
        return services;
    }
}

/// <summary>
/// Фабрика для <c>dotnet ef migrations add</c>: база не нужна, строка подключения — заглушка.
/// Для <c>dotnet ef database update</c> обязательно передавайте <c>--connection</c>: без него
/// команда пытается подключиться к несуществующей <c>design_time_unused</c> (так безопаснее —
/// случайный <c>database update 0</c> не удалит рабочую базу).
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<DevPlanDbContext>
{
    public DevPlanDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DevPlanDbContext>()
            .UseNpgsql("Host=localhost;Port=5435;Database=design_time_unused;Username=devplan;Password=devplan_dev;Gss Encryption Mode=Disable")
            .UseSnakeCaseNamingConvention()
            .Options;
        return new DevPlanDbContext(options);
    }
}
