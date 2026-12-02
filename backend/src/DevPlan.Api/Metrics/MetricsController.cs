using DevPlan.Api.Auth;
using DevPlan.Api.Workload;
using DevPlan.Domain.Metrics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DevPlan.Api.Metrics;

/// <summary>
/// План / факт и прогноз. Таблица план / факта и ETA доступны тимлиду и выше; объяснение и health
/// приходят вместе со строкой, чтобы интерфейс не пересчитывал формулы.
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.TechLeadOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class MetricsController(
    PlanFactQueries queries,
    TimeProvider clock) : ControllerBase
{
    /// <summary>Таблица план / факт по стадиям с отклонениями, ETA и health.</summary>
    [HttpGet("plan-fact")]
    [ProducesResponseType<PlanFactResponse>(StatusCodes.Status200OK)]
    public async Task<PlanFactResponse> PlanFact(
        [FromQuery] Guid? projectId,
        [FromQuery] bool includeClosed = false)
    {
        var computation = await queries.ComputeAsync(
            projectId,
            stageId: null,
            includeClosed,
            includeArchived: false,
            HttpContext.RequestAborted);
        return new PlanFactResponse(
            computation.GeneratedAt,
            projectId,
            includeClosed,
            computation.Thresholds,
            computation.Rows,
            Summarize(computation.Rows));
    }

    /// <summary>ETA и health по стадиям; при <paramref name="stageId"/> — история снимков стадии.</summary>
    [HttpGet("forecast")]
    [ProducesResponseType<ForecastResponse>(StatusCodes.Status200OK)]
    public async Task<ForecastResponse> Forecast(
        [FromQuery] Guid? projectId,
        [FromQuery] Guid? stageId,
        [FromQuery] bool includeClosed = false)
    {
        var computation = await queries.ComputeAsync(
            projectId,
            stageId,
            includeClosed,
            includeArchived: false,
            HttpContext.RequestAborted);
        var history = stageId is { } id
            ? await queries.HistoryAsync(id, 30, HttpContext.RequestAborted)
            : [];
        return new ForecastResponse(
            clock.GetUtcNow(),
            projectId,
            stageId,
            computation.Thresholds,
            computation.Rows.Select(row => new ForecastStageItem(
                row.StageId,
                row.ProjectId,
                row.ProjectKey,
                row.ProjectName,
                row.StageKey,
                row.StageNumber,
                row.StageTitle,
                row.StageStatus,
                row.OwnerId,
                row.OwnerName,
                row.Forecast)).ToList(),
            history);
    }

    private static PlanFactSummary Summarize(IReadOnlyList<PlanFactRow> rows)
    {
        var plannedTokens = rows.Sum(row => row.Plan.PlannedTokens ?? 0);
        var actualTokens = rows.Sum(row => row.Actual.TokensInPlanBasis);
        return new PlanFactSummary(
            rows.Count,
            rows.Count(row => row.Forecast.Health == StageHealth.OnTrack),
            rows.Count(row => row.Forecast.Health == StageHealth.AtRisk),
            rows.Count(row => row.Forecast.Health == StageHealth.Overdue),
            rows.Count(row => row.Forecast.Health == StageHealth.NoDue),
            rows.Count(row => row.Forecast.Health == StageHealth.NoData),
            rows.Count(row => row.Forecast.Health == StageHealth.Done),
            rows.Count(row => row.Variance.Deviation == PlanFactDeviation.Critical),
            plannedTokens,
            actualTokens,
            MetricsMath.Percent(actualTokens, plannedTokens));
    }
}
