using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Audit;

/// <summary>Чтение аудита: новые записи сверху, фильтры по действию, сущности и автору.</summary>
public sealed class AuditQueries(DevPlanDbContext db)
{
    private const int MaxPageSize = 200;

    public async Task<(IReadOnlyList<AuditItem> Items, int Total)> ListAsync(
        AuditFilter filter, CancellationToken cancellationToken)
    {
        var page = Math.Max(filter.Page, 1);
        var pageSize = Math.Clamp(filter.PageSize, 1, MaxPageSize);
        var query = db.AuditEntries.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            var action = filter.Action.Trim();
            query = query.Where(item => item.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(filter.EntityType))
        {
            var entityType = filter.EntityType.Trim();
            query = query.Where(item => item.EntityType == entityType);
        }

        if (filter.ActorId is { } actorId)
        {
            query = query.Where(item => item.ActorId == actorId);
        }

        if (filter.From is { } from)
        {
            query = query.Where(item => item.CreatedAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(item => item.CreatedAt <= to);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AuditItem(
                item.Id,
                item.CreatedAt,
                item.ActorId,
                item.ActorName,
                item.Action,
                item.EntityType,
                item.EntityId,
                item.Before,
                item.After,
                item.Ip))
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<IReadOnlyList<string>> ActionsAsync(CancellationToken cancellationToken) =>
        await db.AuditEntries.AsNoTracking()
            .Select(item => item.Action)
            .Distinct()
            .OrderBy(action => action)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> EntityTypesAsync(CancellationToken cancellationToken) =>
        await db.AuditEntries.AsNoTracking()
            .Select(item => item.EntityType)
            .Distinct()
            .OrderBy(entityType => entityType)
            .ToListAsync(cancellationToken);
}
