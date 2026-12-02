using DevPlan.Api.Workload;
using DevPlan.Domain.Metrics;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Metrics;

/// <summary>
/// Ежедневный снимок прогноза (FR-PL-06). Снимок уникален по стадии и дате: повторный расчёт
/// обновляет сегодняшнюю запись, история прошлых дней не меняется.
/// </summary>
public sealed class ForecastSnapshotService(
    DevPlanDbContext db,
    PlanFactQueries planFactQueries,
    TimeProvider clock)
{
    public async Task<int> CaptureAsync(DateOnly snapshotDate, CancellationToken cancellationToken)
    {
        var computation = await planFactQueries.ComputeAsync(
            projectId: null,
            stageId: null,
            includeClosed: true,
            includeArchived: false,
            cancellationToken);
        if (computation.Rows.Count == 0)
        {
            return 0;
        }

        var stageIds = computation.Rows.Select(row => row.StageId).ToArray();
        var existing = await db.ForecastSnapshots
            .Where(snapshot => snapshot.SnapshotDate == snapshotDate
                               && stageIds.Contains(snapshot.StageId))
            .ToDictionaryAsync(snapshot => snapshot.StageId, cancellationToken);
        var now = clock.GetUtcNow();
        var saved = 0;

        foreach (var row in computation.Rows)
        {
            if (!existing.TryGetValue(row.StageId, out var snapshot))
            {
                snapshot = new ForecastSnapshot
                {
                    Id = Guid.CreateVersion7(now),
                    StageId = row.StageId,
                    SnapshotDate = snapshotDate,
                };
                db.ForecastSnapshots.Add(snapshot);
            }

            snapshot.ComputedAt = now;
            snapshot.Method = row.Forecast.Method;
            snapshot.EtaDate = row.Forecast.EtaDate;
            snapshot.BeyondHorizon = row.Forecast.BeyondHorizon;
            snapshot.RemainingSteps = row.Forecast.RemainingSteps;
            snapshot.RemainingTokens = row.Forecast.RemainingTokens;
            snapshot.Velocity = row.Forecast.Velocity;
            snapshot.Confidence = row.Forecast.Confidence;
            snapshot.Health = row.Forecast.Health;
            snapshot.Explanation = row.Forecast.Explanation;
            saved++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return saved;
    }

    public async Task<int> CaptureTodayAsync(CancellationToken cancellationToken)
    {
        var timeZone = await OrganizationTimeZoneAsync(cancellationToken);
        var today = WorkloadTime.Today(clock.GetUtcNow(), timeZone);
        return await CaptureAsync(today, cancellationToken);
    }

    private async Task<TimeZoneInfo> OrganizationTimeZoneAsync(CancellationToken cancellationToken)
    {
        var timeZone = await db.Organizations.AsNoTracking()
            .Where(item => item.Id == DevPlan.Domain.Organizations.Organization.DefaultId)
            .Select(item => item.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);
        return WorkloadTime.Resolve(timeZone);
    }
}
