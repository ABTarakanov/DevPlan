using DevPlan.Api.Auth;
using DevPlan.Api.Ingest;
using DevPlan.Api.Projects;
using DevPlan.Domain.Harness;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DevPlan.Api.Dashboard;

/// <summary>Сводка для главного экрана: пользователи, проекты, стадии, unmapped и агенты онлайн.</summary>
[ApiController]
[Route("api/v1/dashboard")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
public sealed class DashboardController(
    DevPlanDbContext db,
    ProjectQueries queries,
    TimeProvider clock,
    IOptions<HarnessOptions> options) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<DashboardResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<DashboardResponse> Get(CancellationToken cancellationToken)
    {
        var onlineSince = clock.GetUtcNow() - options.Value.OnlineWindow;
        var counts = await queries.DashboardCountsAsync(cancellationToken);
        return new(
            Users: await db.Users.CountAsync(cancellationToken),
            Projects: counts.Projects,
            Stages: counts.Stages,
            AgentsOnline: await db.Agents.CountAsync(
                a => a.Status == AgentStatus.Active && a.LastSeenAt >= onlineSince, cancellationToken),
            Unmapped: counts.Unmapped,
            GeneratedAt: clock.GetUtcNow());
    }
}

public sealed record DashboardResponse(
    int Users,
    int Projects,
    int Stages,
    int AgentsOnline,
    int Unmapped,
    DateTimeOffset GeneratedAt);
