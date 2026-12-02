using DevPlan.Api.Audit;
using DevPlan.Api.Workload;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Organizations;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Retention;

/// <summary>
/// Плановая очистка по срокам из ТЗ 8.4. Сырые ходы сначала агрегируются в <c>daily_metrics</c>
/// и только потом удаляются — в одной транзакции, чтобы обрыв не потерял историю.
/// </summary>
public sealed partial class RetentionService(
    DevPlanDbContext db,
    RetentionSettingsService settingsService,
    AuditService audit,
    TimeProvider clock,
    ILogger<RetentionService> logger)
{
    public async Task<RetentionCleanupResult> RunAsync(
        Guid? actorId, CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var timeZone = await OrganizationTimeZoneAsync(cancellationToken);
        var turnsCutoff = now.AddDays(-settings.TurnsDays);
        var sessionsCutoff = now.AddMonths(-settings.SessionsMonths);
        var commitsCutoff = now.AddMonths(-settings.CommitsMonths);
        var dailyMetricsCutoff = now.AddMonths(-settings.DailyMetricsMonths);
        var forecastCutoff = now.AddMonths(-settings.ForecastMonths);
        var auditCutoff = now.AddMonths(-settings.AuditMonths);
        var ingestCutoff = now.AddDays(-settings.IngestDays);
        var alertsCutoff = now.AddMonths(-settings.AlertsMonths);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var oldTurns = await (from turn in db.WorkTurns.AsNoTracking()
                              join session in db.WorkSessions.AsNoTracking()
                                  on turn.SessionId equals session.Id
                              where turn.StartedAt < turnsCutoff
                              select new OldTurn(
                                  session.UserId,
                                  turn.ProjectId,
                                  turn.StageId,
                                  turn.SessionId,
                                  turn.StartedAt,
                                  turn.ActiveSeconds,
                                  turn.WaitSeconds,
                                  turn.BreakSeconds,
                                  turn.TokensInput,
                                  turn.TokensOutput,
                                  turn.TokensCacheCreation,
                                  turn.TokensCacheRead))
            .ToListAsync(cancellationToken);

        var affected = oldTurns
            .GroupBy(turn => new DailyKey(
                turn.UserId,
                turn.ProjectId,
                turn.StageId,
                WorkloadTime.LocalDate(turn.StartedAt, timeZone)))
            .Select(group => new DailyGroup(
                group.Key,
                group.Select(turn => turn.SessionId).Distinct().Count(),
                group.Count(),
                group.Sum(turn => turn.ActiveSeconds),
                group.Sum(turn => turn.WaitSeconds),
                group.Sum(turn => turn.BreakSeconds),
                group.Sum(turn => turn.TokensInput),
                group.Sum(turn => turn.TokensOutput),
                group.Sum(turn => turn.TokensCacheCreation),
                group.Sum(turn => turn.TokensCacheRead)))
            .ToList();

        await MergeDailyMetricsAsync(affected, now, cancellationToken);

        var deletedTurns = oldTurns.Count == 0
            ? 0
            : await db.WorkTurns
                .Where(turn => turn.StartedAt < turnsCutoff)
                .ExecuteDeleteAsync(cancellationToken);

        var deletedSessions = await db.WorkSessions
            .Where(session => session.EndedAt < sessionsCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var deletedCommits = await db.Commits
            .Where(commit => commit.CommittedAt < commitsCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var deletedForecastSnapshots = await db.ForecastSnapshots
            .Where(snapshot => snapshot.ComputedAt < forecastCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var deletedDailyMetrics = await db.DailyMetrics
            .Where(metric => metric.WorkDate < DateOnly.FromDateTime(dailyMetricsCutoff.UtcDateTime))
            .ExecuteDeleteAsync(cancellationToken);
        var deletedAuditEntries = await db.AuditEntries
            .Where(entry => entry.CreatedAt < auditCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var deletedIngestBatches = await db.IngestBatches
            .Where(batch => batch.ReceivedAt < ingestCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var deletedIngestEvents = await db.IngestEvents
            .Where(item => item.ReceivedAt < ingestCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var deletedAlerts = await db.Alerts
            .Where(alert => alert.Status == AlertStatus.Resolved
                            && alert.ResolvedAt != null
                            && alert.ResolvedAt < alertsCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var result = new RetentionCleanupResult(
            affected.Count,
            deletedTurns,
            deletedSessions,
            deletedCommits,
            deletedForecastSnapshots,
            deletedAuditEntries,
            deletedIngestBatches,
            deletedIngestEvents,
            deletedAlerts);
        await audit.RecordAsync(
            actorId,
            AuditActions.RetentionCleanup,
            "Organization",
            Organization.DefaultId.ToString(),
            null,
            new { settings, result, dailyMetricsDeleted = deletedDailyMetrics },
            cancellationToken);
        LogCompleted(
            logger,
            result.AggregatedDailyMetrics,
            result.DeletedTurns,
            result.DeletedSessions,
            result.DeletedCommits,
            result.DeletedForecastSnapshots,
            result.DeletedAuditEntries,
            result.DeletedIngestBatches,
            result.DeletedAlerts,
            actorId?.ToString() ?? "system");
        return result;
    }

    /// <summary>
    /// Дописывает старые ходы в существующие дневные агрегаты. Повторный запуск не теряет
    /// ранее сохранённые суммы: ходы, которые уже удалены, повторно не агрегируются.
    /// </summary>
    private async Task MergeDailyMetricsAsync(
        IReadOnlyList<DailyGroup> groups,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (groups.Count == 0)
        {
            return;
        }

        var userIds = groups.Select(group => group.Key.UserId).Distinct().ToArray();
        var minDate = groups.Min(group => group.Key.Date);
        var maxDate = groups.Max(group => group.Key.Date);
        var existing = await db.DailyMetrics
            .Where(metric => userIds.Contains(metric.UserId)
                             && metric.WorkDate >= minDate
                             && metric.WorkDate <= maxDate)
            .ToListAsync(cancellationToken);
        var byKey = existing.ToDictionary(
            metric => new DailyKey(metric.UserId, metric.ProjectId, metric.StageId, metric.WorkDate),
            metric => metric);

        foreach (var group in groups)
        {
            if (!byKey.TryGetValue(group.Key, out var metric))
            {
                metric = new DailyMetric
                {
                    Id = Guid.NewGuid(),
                    UserId = group.Key.UserId,
                    ProjectId = group.Key.ProjectId,
                    StageId = group.Key.StageId,
                    WorkDate = group.Key.Date,
                    ComputedAt = now,
                };
                db.DailyMetrics.Add(metric);
                byKey[group.Key] = metric;
            }

            metric.ActiveSeconds += group.ActiveSeconds;
            metric.WaitSeconds += group.WaitSeconds;
            metric.BreakSeconds += group.BreakSeconds;
            metric.TokensInput += group.TokensInput;
            metric.TokensOutput += group.TokensOutput;
            metric.TokensCacheCreation += group.TokensCacheCreation;
            metric.TokensCacheRead += group.TokensCacheRead;
            metric.Sessions += group.Sessions;
            metric.Turns += group.Turns;
            metric.ComputedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<TimeZoneInfo> OrganizationTimeZoneAsync(CancellationToken cancellationToken)
    {
        var zone = await db.Organizations.AsNoTracking()
            .Where(item => item.Id == Organization.DefaultId)
            .Select(item => item.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);
        return WorkloadTime.Resolve(zone);
    }

    [LoggerMessage(LogLevel.Information,
        "Retention: агрегировано {Aggregated} дней, удалено ходов {Turns}, сессий {Sessions}, " +
        "коммитов {Commits}, снимков {Snapshots}, записей аудита {AuditEntries}, " +
        "ingest-батчей {IngestBatches}, алертов {Alerts}; запуск {ActorId}")]
    private static partial void LogCompleted(
        ILogger logger,
        int aggregated,
        int turns,
        int sessions,
        int commits,
        int snapshots,
        int auditEntries,
        int ingestBatches,
        int alerts,
        string actorId);

    private sealed record OldTurn(
        Guid UserId,
        Guid? ProjectId,
        Guid? StageId,
        Guid SessionId,
        DateTimeOffset StartedAt,
        double ActiveSeconds,
        double WaitSeconds,
        double BreakSeconds,
        long TokensInput,
        long TokensOutput,
        long TokensCacheCreation,
        long TokensCacheRead);

    private sealed record DailyKey(
        Guid UserId,
        Guid? ProjectId,
        Guid? StageId,
        DateOnly Date);

    private sealed record DailyGroup(
        DailyKey Key,
        int Sessions,
        int Turns,
        double ActiveSeconds,
        double WaitSeconds,
        double BreakSeconds,
        long TokensInput,
        long TokensOutput,
        long TokensCacheCreation,
        long TokensCacheRead);
}
