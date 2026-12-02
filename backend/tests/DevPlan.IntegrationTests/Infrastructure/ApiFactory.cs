using DevPlan.Domain.Organizations;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Respawn;

[assembly: AssemblyFixture(typeof(DevPlan.IntegrationTests.Infrastructure.ApiFactory))]
// Все тесты работают с одной базой и очищают её перед собой — параллельно нельзя.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace DevPlan.IntegrationTests.Infrastructure;

/// <summary>API в памяти теста с явной строкой подключения.</summary>
public class ConfiguredApiFactory : WebApplicationFactory<Program>
{
    public ConfiguredApiFactory(string connectionString)
    {
        TestDatabase.EnsureTestDatabaseName(new NpgsqlConnectionStringBuilder(connectionString).Database);
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
    }
}

/// <summary>
/// Общая фикстура сборки: API, подключённый к тестовой базе. При старте база создаётся и мигрируется;
/// <see cref="ResetDatabaseAsync"/> очищает данные перед каждым тестом.
/// </summary>
public sealed class ApiFactory() : ConfiguredApiFactory(TestDatabase.ConnectionString()), IAsyncLifetime
{
    private Respawner? respawner;

    public TestClock Clock { get; } = new();

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await TestDatabase.EnsureCreatedAsync(ConnectionString, cancellationToken);

        await using (var scope = Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<DevPlanDbContext>();
            TestDatabase.EnsureTestDatabaseName(context.Database.GetDbConnection().Database);
            await context.Database.MigrateAsync(cancellationToken);
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            TablesToIgnore = ["__EFMigrationsHistory", "roles", "organizations"],
        });
    }

    public async Task ResetDatabaseAsync(CancellationToken cancellationToken)
    {
        TestDatabase.EnsureTestDatabaseName(new NpgsqlConnectionStringBuilder(ConnectionString).Database);
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await respawner!.ResetAsync(connection);

        // Respawn не трогает organizations (на неё ссылаются пользователи), но тесты меняют
        // пороги прогноза и сроки retention. Возвращаем настройки к значениям по умолчанию,
        // иначе результат зависит от порядка тестов.
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DevPlanDbContext>();
        var organization = await db.Organizations
            .SingleAsync(item => item.Id == Organization.DefaultId, cancellationToken);
        organization.PlanFactWarningPercent = Organization.DefaultPlanFactWarningPercent;
        organization.PlanFactCriticalPercent = Organization.DefaultPlanFactCriticalPercent;
        organization.AtRiskDays = Organization.DefaultAtRiskDays;
        organization.IdleStageDays = Organization.DefaultIdleStageDays;
        organization.AgentOfflineHours = Organization.DefaultAgentOfflineHours;
        organization.TokenSpikeMultiplier = Organization.DefaultTokenSpikeMultiplier;
        organization.TokenSpikeMinTokens = Organization.DefaultTokenSpikeMinTokens;
        organization.RetentionTurnsDays = Organization.DefaultRetentionTurnsDays;
        organization.RetentionSessionsMonths = Organization.DefaultRetentionSessionsMonths;
        organization.RetentionCommitsMonths = Organization.DefaultRetentionCommitsMonths;
        organization.RetentionDailyMetricsMonths = Organization.DefaultRetentionDailyMetricsMonths;
        organization.RetentionForecastMonths = Organization.DefaultRetentionForecastMonths;
        organization.RetentionAuditMonths = Organization.DefaultRetentionAuditMonths;
        organization.RetentionIngestDays = Organization.DefaultRetentionIngestDays;
        organization.RetentionAlertsMonths = Organization.DefaultRetentionAlertsMonths;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<T> WithDatabaseAsync<T>(Func<DevPlanDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<DevPlanDbContext>());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}

/// <summary>Базовый класс теста с записью в базу: перед каждым тестом база очищается.</summary>
public abstract class IntegrationTest(ApiFactory factory) : IAsyncLifetime
{
    protected ApiFactory Factory { get; } = factory;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public virtual async ValueTask InitializeAsync()
    {
        await Factory.ResetDatabaseAsync(Ct);
    }

    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
