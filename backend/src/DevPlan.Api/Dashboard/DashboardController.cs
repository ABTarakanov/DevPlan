using DevPlan.Api.Auth;
using DevPlan.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Dashboard;

/// <summary>Сводка для главного экрана. Пока реальных проектов и стадий нет — нули; этап 02 их заполнит.</summary>
[ApiController]
[Route("api/v1/dashboard")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.FullAccess)]
public sealed class DashboardController(DevPlanDbContext db) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<DashboardResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<DashboardResponse> Get(CancellationToken cancellationToken) => new(
        Users: await db.Users.CountAsync(cancellationToken),
        Projects: 0,
        Stages: 0,
        AgentsOnline: 0,
        GeneratedAt: DateTimeOffset.UtcNow);
}

public sealed record DashboardResponse(
    int Users,
    int Projects,
    int Stages,
    int AgentsOnline,
    DateTimeOffset GeneratedAt);
