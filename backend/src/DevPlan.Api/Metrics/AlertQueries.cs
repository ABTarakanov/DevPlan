using DevPlan.Domain.Metrics;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Metrics;

/// <summary>Чтение алертов и счётчики для дашборда. Ссылка ведёт на стадию или экран агентов.</summary>
public sealed class AlertQueries(DevPlanDbContext db)
{
    public async Task<IReadOnlyList<AlertItem>> ListAsync(
        AlertStatus? status,
        AlertType? type,
        int take,
        CancellationToken cancellationToken)
    {
        var query = db.Alerts.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(alert => alert.Status == status);
        }

        if (type is not null)
        {
            query = query.Where(alert => alert.Type == type);
        }

        var alerts = await query
            .OrderBy(alert => alert.Status == AlertStatus.Open ? 0 : alert.Status == AlertStatus.Acknowledged ? 1 : 2)
            .ThenByDescending(alert => alert.Severity)
            .ThenByDescending(alert => alert.CreatedAt)
            .Take(Math.Clamp(take, 1, 500))
            .ToListAsync(cancellationToken);
        return await MapAsync(alerts, cancellationToken);
    }

    public async Task<AlertItem?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var alert = await db.Alerts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return alert is null ? null : (await MapAsync([alert], cancellationToken)).Single();
    }

    public async Task<(int Open, int Acknowledged, int Resolved)> CountsAsync(
        CancellationToken cancellationToken)
    {
        var rows = await db.Alerts.AsNoTracking()
            .GroupBy(alert => alert.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        return (
            rows.FirstOrDefault(row => row.Status == AlertStatus.Open)?.Count ?? 0,
            rows.FirstOrDefault(row => row.Status == AlertStatus.Acknowledged)?.Count ?? 0,
            rows.FirstOrDefault(row => row.Status == AlertStatus.Resolved)?.Count ?? 0);
    }

    public async Task<IReadOnlyList<AlertItem>> ActiveForDashboardAsync(
        int take, CancellationToken cancellationToken)
    {
        var alerts = await db.Alerts.AsNoTracking()
            .Where(alert => alert.Status != AlertStatus.Resolved)
            .OrderBy(alert => alert.Severity == AlertSeverity.Critical ? 0 : 1)
            .ThenByDescending(alert => alert.CreatedAt)
            .Take(Math.Clamp(take, 1, 50))
            .ToListAsync(cancellationToken);
        return await MapAsync(alerts, cancellationToken);
    }

    public async Task<IReadOnlyList<AlertItem>> MapAsync(
        IReadOnlyList<Alert> alerts, CancellationToken cancellationToken)
    {
        var userIds = alerts
            .Select(alert => alert.AcknowledgedBy)
            .Concat(alerts.Select(alert => alert.ResolvedBy))
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var users = await db.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.DisplayName.Length > 0 ? user.DisplayName : user.UserName ?? "",
                cancellationToken);

        return alerts.Select(alert => new AlertItem(
            alert.Id,
            alert.Type,
            alert.Severity,
            alert.EntityType,
            alert.EntityId,
            alert.Message,
            alert.Status,
            alert.CreatedAt,
            alert.UpdatedAt,
            alert.AcknowledgedAt,
            alert.AcknowledgedBy,
            alert.AcknowledgedBy is { } acknowledgedBy
                ? users.GetValueOrDefault(acknowledgedBy)
                : null,
            alert.ResolvedAt,
            alert.ResolvedBy,
            alert.ResolvedBy is { } resolvedBy ? users.GetValueOrDefault(resolvedBy) : null,
            alert.EntityType == AlertEntityTypes.Stage
                ? $"/stages/{alert.EntityId}"
                : alert.EntityType == AlertEntityTypes.Agent
                    ? "/agents"
                    : null)).ToList();
    }
}
