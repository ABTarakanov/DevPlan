using System.Globalization;
using DevPlan.Api.Workload;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Projects;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Metrics;

public sealed record AlertSynchronizationResult(int Open, int Created, int Updated, int Resolved);

public sealed class AlertOperationException(int statusCode, string title) : Exception(title)
{
    public int StatusCode { get; } = statusCode;

    public string Title { get; } = title;
}

/// <summary>
/// Расчёт и синхронизация алертов: риск, просрочка, простой стадии, офлайн агента и всплеск токенов.
/// Один открытый алерт на тип и сущность; условие исчезло — алерт закрывается автоматически.
/// </summary>
public sealed class AlertService(
    DevPlanDbContext db,
    PlanFactQueries planFactQueries,
    TimeProvider clock)
{
    private const string SynchronizationLock = "alerts:synchronize";

    public async Task<AlertSynchronizationResult> SynchronizeAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await DatabaseLocks.LockAsync(db, SynchronizationLock, cancellationToken);

        var computation = await planFactQueries.ComputeAsync(
            projectId: null,
            stageId: null,
            includeClosed: true,
            includeArchived: false,
            cancellationToken);
        var now = clock.GetUtcNow();
        var desired = BuildDesiredAlerts(computation);
        await AddAgentAlertsAsync(
            desired, now, computation.Thresholds, computation.OrganizationTimeZone, cancellationToken);

        var existing = await db.Alerts
            .Where(alert => alert.OrganizationId == Organization.DefaultId
                            && alert.Status != AlertStatus.Resolved)
            .ToListAsync(cancellationToken);
        var byKey = existing.ToDictionary(
            alert => Key(alert.Type, alert.EntityType, alert.EntityId));

        var created = 0;
        var updated = 0;
        foreach (var (key, alert) in desired)
        {
            if (byKey.TryGetValue(key, out var current))
            {
                if (current.Message != alert.Message || current.Severity != alert.Severity)
                {
                    current.Message = alert.Message;
                    current.Severity = alert.Severity;
                    current.UpdatedAt = now;
                    updated++;
                }

                continue;
            }

            db.Alerts.Add(new Alert
            {
                Id = Guid.CreateVersion7(now),
                OrganizationId = Organization.DefaultId,
                Type = alert.Type,
                Severity = alert.Severity,
                EntityType = alert.EntityType,
                EntityId = alert.EntityId,
                Message = alert.Message,
                Status = AlertStatus.Open,
                CreatedAt = now,
                UpdatedAt = now,
            });
            created++;
        }

        var resolved = 0;
        foreach (var alert in existing)
        {
            if (desired.ContainsKey(Key(alert.Type, alert.EntityType, alert.EntityId)))
            {
                continue;
            }

            alert.Status = AlertStatus.Resolved;
            alert.ResolvedAt = now;
            alert.UpdatedAt = now;
            resolved++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AlertSynchronizationResult(existing.Count + created - resolved, created, updated, resolved);
    }

    public async Task AcknowledgeAsync(Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        var alert = await db.Alerts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new AlertOperationException(StatusCodes.Status404NotFound, "Алерт не найден.");
        if (alert.Status == AlertStatus.Resolved)
        {
            throw new AlertOperationException(
                StatusCodes.Status409Conflict, "Алерт уже закрыт.");
        }

        var now = clock.GetUtcNow();
        alert.Status = AlertStatus.Acknowledged;
        alert.AcknowledgedAt ??= now;
        alert.AcknowledgedBy ??= actorId;
        alert.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ResolveAsync(Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        var alert = await db.Alerts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new AlertOperationException(StatusCodes.Status404NotFound, "Алерт не найден.");
        if (alert.Status == AlertStatus.Resolved)
        {
            return;
        }

        var now = clock.GetUtcNow();
        alert.Status = AlertStatus.Resolved;
        alert.ResolvedAt = now;
        alert.ResolvedBy = actorId;
        alert.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Dictionary<AlertKey, DesiredAlert> BuildDesiredAlerts(
        PlanFactComputation computation)
    {
        var desired = new Dictionary<AlertKey, DesiredAlert>();
        foreach (var row in computation.Rows)
        {
            if (row.Forecast.Health == StageHealth.AtRisk)
            {
                Add(row.StageId, AlertType.AtRisk, AlertSeverity.Warning,
                    $"Стадия «{row.StageTitle}» ({row.ProjectKey}) в риске: ETA {FormatDate(row.Forecast.EtaDate)} позже срока {FormatDate(row.Forecast.DueDate)}.");
            }
            else if (row.Forecast.Health == StageHealth.Overdue)
            {
                var eta = row.Forecast.BeyondHorizon
                    ? "позже чем через год"
                    : FormatDate(row.Forecast.EtaDate);
                Add(row.StageId, AlertType.Overdue, AlertSeverity.Critical,
                    $"Стадия «{row.StageTitle}» ({row.ProjectKey}) просрочена: срок {FormatDate(row.Forecast.DueDate)}, ETA {eta}.");
            }

            if (row.StageStatus is StageStatus.InProgress or StageStatus.AcceptanceIssues)
            {
                var lastDate = row.Actual.LastActivityDate
                    ?? (row.ActualStart is { } actualStart
                        ? WorkloadTime.LocalDate(
                            actualStart, WorkloadTime.Resolve(computation.OrganizationTimeZone))
                        : WorkloadTime.LocalDate(
                            row.CreatedAt, WorkloadTime.Resolve(computation.OrganizationTimeZone)));
                var today = computation.Today;
                var idleDays = today.DayNumber - lastDate.DayNumber;
                if (idleDays >= computation.Thresholds.IdleStageDays)
                {
                    Add(row.StageId, AlertType.Idle, AlertSeverity.Warning,
                        $"Нет активности {idleDays} дн.: стадия «{row.StageTitle}» ({row.ProjectKey}) в работе с {FormatDate(lastDate)}.");
                }
            }

            AddTokenSpike(row, computation, desired);
        }

        return desired;

        void Add(Guid stageId, AlertType type, AlertSeverity severity, string message)
        {
            var key = Key(type, AlertEntityTypes.Stage, stageId);
            desired.TryAdd(key, new DesiredAlert(type, severity, AlertEntityTypes.Stage, stageId, message));
        }
    }

    private static void AddTokenSpike(
        PlanFactRow row,
        PlanFactComputation computation,
        Dictionary<AlertKey, DesiredAlert> desired)
    {
        if (!computation.TokenDays.TryGetValue(row.StageId, out var days) || days.Count == 0)
        {
            return;
        }

        // Смотрим последний завершённый день: сегодняшние данные ещё неполные.
        var spikeDate = computation.Today.AddDays(-1);
        var spikeDay = days.FirstOrDefault(day => day.Date == spikeDate);
        if (spikeDay is null || spikeDay.Tokens < computation.Thresholds.TokenSpikeMinTokens)
        {
            return;
        }

        var baseline = days
            .Where(day => day.Date < spikeDate)
            .TakeLast(7)
            .Select(day => day.Tokens)
            .ToList();
        if (baseline.Count == 0)
        {
            return;
        }

        var average = baseline.Average(value => (double)value);
        if (average <= 0
            || spikeDay.Tokens < average * (double)computation.Thresholds.TokenSpikeMultiplier)
        {
            return;
        }

        var key = Key(AlertType.TokenSpike, AlertEntityTypes.Stage, row.StageId);
        desired.TryAdd(key, new DesiredAlert(
            AlertType.TokenSpike,
            AlertSeverity.Warning,
            AlertEntityTypes.Stage,
            row.StageId,
            $"Всплеск токенов на стадии «{row.StageTitle}» ({row.ProjectKey}): {spikeDay.Tokens:#,0} за {FormatDate(spikeDate)} против среднего {average:#,0}."));
    }

    private async Task AddAgentAlertsAsync(
        Dictionary<AlertKey, DesiredAlert> desired,
        DateTimeOffset now,
        ForecastThresholds thresholds,
        string organizationTimeZone,
        CancellationToken cancellationToken)
    {
        var timeZone = WorkloadTime.Resolve(organizationTimeZone);
        var offlineBefore = now.AddHours(-thresholds.AgentOfflineHours);
        var agents = await db.Agents.AsNoTracking()
            .Where(agent => agent.Status == DevPlan.Domain.Harness.AgentStatus.Active
                            && agent.LastSeenAt < offlineBefore)
            .Select(agent => new { agent.Id, agent.Name, LastSeenAt = agent.LastSeenAt!.Value })
            .ToListAsync(cancellationToken);
        foreach (var agent in agents)
        {
            var hours = Math.Max(1, (int)Math.Floor((now - agent.LastSeenAt).TotalHours));
            var key = Key(AlertType.AgentOffline, AlertEntityTypes.Agent, agent.Id);
            desired[key] = new DesiredAlert(
                AlertType.AgentOffline,
                AlertSeverity.Warning,
                AlertEntityTypes.Agent,
                agent.Id,
                $"Агент «{agent.Name}» не выходил на связь {hours} ч (последний раз {FormatDate(WorkloadTime.LocalDate(agent.LastSeenAt, timeZone))}).");
        }
    }

    private static AlertKey Key(AlertType type, string entityType, Guid entityId) =>
        new(type, entityType, entityId);

    private static string FormatDate(DateOnly? date) =>
        date?.ToString("dd.MM.yyyy", CultureInfo.GetCultureInfo("ru-RU")) ?? "—";

    private sealed record AlertKey(AlertType Type, string EntityType, Guid EntityId);

    private sealed record DesiredAlert(
        AlertType Type,
        AlertSeverity Severity,
        string EntityType,
        Guid EntityId,
        string Message);
}
