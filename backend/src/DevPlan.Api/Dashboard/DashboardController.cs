using DevPlan.Api.Auth;
using DevPlan.Api.Ingest;
using DevPlan.Api.Metrics;
using DevPlan.Api.Projects;
using DevPlan.Api.Workload;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Users;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Dashboard;

/// <summary>
/// Сводка для главного экрана: проекты, стадии, unmapped, агенты, health, перегрузка, ближайшие
/// завершения и активные алерты. Числа и списки считаются по тем же формулам, что план / факт.
/// </summary>
[ApiController]
[Route("api/v1/dashboard")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
public sealed class DashboardController(
    DevPlanDbContext db,
    ProjectQueries queries,
    PlanFactQueries planFactQueries,
    AlertQueries alertQueries,
    WorkloadQueries workloadQueries,
    UserManager<AppUser> userManager,
    DashboardCache cache,
    TimeProvider clock,
    IOptions<HarnessOptions> options) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<DashboardResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<DashboardResponse> Get(CancellationToken cancellationToken)
    {
        var canManage = User.IsInRole(AccessRoles.Admin)
            || User.IsInRole(AccessRoles.Manager)
            || User.IsInRole(AccessRoles.TechLead);
        return cache.GetOrCreateAsync(
            $"dashboard|{canManage}",
            () => BuildAsync(canManage, cancellationToken),
            cancellationToken);
    }

    private async Task<DashboardResponse> BuildAsync(bool canManage, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var onlineSince = now - options.Value.OnlineWindow;
        var counts = await queries.DashboardCountsAsync(cancellationToken);
        var planFact = await planFactQueries.ComputeAsync(
            projectId: null,
            stageId: null,
            includeClosed: false,
            includeArchived: false,
            cancellationToken);
        var organizationTimeZone = await db.Organizations.AsNoTracking()
            .Where(item => item.Id == Organization.DefaultId)
            .Select(item => item.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);
        var today = WorkloadTime.Today(now, WorkloadTime.Resolve(organizationTimeZone));
        var actorId = Guid.TryParse(userManager.GetUserId(User), out var parsedActor)
            ? parsedActor
            : Guid.Empty;
        var workload = await workloadQueries.TeamAsync(
            today, today, projectId: null, actorId, canManage, cancellationToken);
        var overloaded = workload.Members.Count(member =>
            member.Today.LoadPercent is { } load && load > 100m);

        var alerts = await alertQueries.ActiveForDashboardAsync(10, cancellationToken);
        var alertCounts = await alertQueries.CountsAsync(cancellationToken);
        var riskStages = planFact.Rows
            .Where(row => row.Forecast.Health is StageHealth.AtRisk or StageHealth.Overdue)
            .OrderBy(row => row.Forecast.Health == StageHealth.Overdue ? 0 : 1)
            .ThenBy(row => row.Forecast.DueDate)
            .Take(8)
            .Select(ToDashboardStage)
            .ToList();
        var upcoming = planFact.Rows
            .Where(row => row.Forecast.DueDate is { } due
                          && due >= today
                          && due <= today.AddDays(7)
                          && !MetricsMath.IsClosed(row.StageStatus))
            .OrderBy(row => row.Forecast.DueDate)
            .Take(8)
            .Select(ToDashboardStage)
            .ToList();

        return new DashboardResponse(
            Users: await db.Users.CountAsync(cancellationToken),
            Projects: counts.Projects,
            Stages: counts.Stages,
            AgentsOnline: await db.Agents.CountAsync(
                agent => agent.Status == AgentStatus.Active && agent.LastSeenAt >= onlineSince,
                cancellationToken),
            Unmapped: counts.Unmapped,
            StagesAtRisk: planFact.Rows.Count(row => row.Forecast.Health == StageHealth.AtRisk),
            StagesOverdue: planFact.Rows.Count(row => row.Forecast.Health == StageHealth.Overdue),
            StagesNoData: planFact.Rows.Count(row => row.Forecast.Health == StageHealth.NoData),
            OverloadedPeople: overloaded,
            OpenAlerts: alertCounts.Open + alertCounts.Acknowledged,
            RiskStages: riskStages,
            UpcomingCompletions: upcoming,
            RecentAlerts: alerts,
            GeneratedAt: now);
    }

    private static DashboardStage ToDashboardStage(PlanFactRow row) => new(
        row.StageId,
        row.ProjectId,
        row.ProjectKey,
        row.ProjectName,
        row.StageKey,
        row.StageTitle,
        row.Forecast.Health,
        row.Forecast.DueDate,
        row.Forecast.EtaDate,
        row.Forecast.ProgressPercent);
}

public sealed record DashboardStage(
    Guid StageId,
    Guid ProjectId,
    string ProjectKey,
    string ProjectName,
    string StageKey,
    string StageTitle,
    StageHealth Health,
    DateOnly? DueDate,
    DateOnly? EtaDate,
    decimal? ProgressPercent);

public sealed record DashboardResponse(
    int Users,
    int Projects,
    int Stages,
    int AgentsOnline,
    int Unmapped,
    int StagesAtRisk,
    int StagesOverdue,
    int StagesNoData,
    int OverloadedPeople,
    int OpenAlerts,
    IReadOnlyList<DashboardStage> RiskStages,
    IReadOnlyList<DashboardStage> UpcomingCompletions,
    IReadOnlyList<AlertItem> RecentAlerts,
    DateTimeOffset GeneratedAt);
