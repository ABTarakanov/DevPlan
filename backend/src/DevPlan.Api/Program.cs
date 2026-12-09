using DevPlan.Api.Audit;
using DevPlan.Api.Auth;
using DevPlan.Api.Contract;
using DevPlan.Api.Dashboard;
using DevPlan.Api.Health;
using DevPlan.Api.Ingest;
using DevPlan.Api.Metrics;
using DevPlan.Api.Projects;
using DevPlan.Api.Reports;
using DevPlan.Api.Retention;
using DevPlan.Api.Security;
using DevPlan.Api.Users;
using DevPlan.Api.Workload;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using NLog.Web;

// Команды (README):
//   openapi <путь>        — записать документ OpenAPI (генерация клиента фронта);
//   users create-admin    — создать администратора;
//   users reset-2fa <login> — сбросить второй фактор;
//   security two-factor on|off — второй фактор при входе для всех.
var openApiOutput = OpenApiDocumentFile.OutputPath(args);
var isUserCommand = UserCommands.IsCommand(args);
var isSecurityCommand = SecurityCommands.IsCommand(args);
var isAgentCommand = AgentCommands.IsCommand(args);

var builder = WebApplication.CreateBuilder(openApiOutput is null && !isUserCommand && !isSecurityCommand && !isAgentCommand ? args : []);

builder.Logging.ClearProviders();
builder.Host.UseNLog();

var connectionString = builder.Configuration.GetConnectionString("Default");
if (openApiOutput is not null)
{
    connectionString = "Host=localhost;Database=openapi_unused";
}
else if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Не задана строка подключения к базе: укажите ConnectionStrings__Default (см. .env.example и README).");
}

builder.Services.AddDevPlanDatabase(connectionString);
builder.Services.AddDevPlanAuth(builder.Configuration);
builder.Services.AddHarnessIngest(builder.Configuration);
builder.Services.AddScoped<ProjectQueries>();
builder.Services.AddScoped<StagePlanQueries>();
builder.Services.AddScoped<StagePlanService>();
builder.Services.AddScoped<StageMappingService>();
builder.Services.AddScoped<UnmappedService>();
builder.Services.AddScoped<WorkloadQueries>();
builder.Services.AddScoped<WorkloadService>();
builder.Services.AddScoped<ForecastSettingsService>();
builder.Services.AddSingleton<PlanFactCache>();
builder.Services.AddSingleton<DashboardCache>();
builder.Services.AddScoped<PlanFactQueries>();
builder.Services.AddScoped<AlertService>();
builder.Services.AddScoped<AlertQueries>();
builder.Services.AddScoped<ForecastSnapshotService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<AuditQueries>();
builder.Services.AddScoped<ReportQueries>();
builder.Services.AddScoped<RetentionSettingsService>();
builder.Services.AddScoped<RetentionService>();
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<MetricsWorker>();
    builder.Services.AddHostedService<RetentionWorker>();
}

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(DatabaseHealthCheck.Name);
builder.Services.AddApiContract();

var app = builder.Build();

if (openApiOutput is not null)
{
    await OpenApiDocumentFile.WriteAsync(app.Services, openApiOutput);
    return 0;
}

if (isUserCommand)
{
    return await UserCommands.RunAsync(app.Services, args, new SystemConsoleIo());
}

if (isSecurityCommand)
{
    return await SecurityCommands.RunAsync(app.Services, args, new SystemConsoleIo());
}

if (isAgentCommand)
{
    return await AgentCommands.RunAsync(app.Services, args, new SystemConsoleIo());
}

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await DatabaseMigrator.MigrateWithRetryAsync(
        scope.ServiceProvider.GetRequiredService<DevPlanDbContext>(),
        app.Logger,
        app.Lifetime.ApplicationStopping);

    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponse.WriteAsync }).AllowAnonymous();
app.MapControllers();

await app.RunAsync();
return 0;

/// <summary>Точка входа API; нужна WebApplicationFactory в тестах.</summary>
public partial class Program;
