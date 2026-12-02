using System.Text.Json;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Organizations;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Audit;

/// <summary>
/// Запись значимых действий. Аудит не должен ломать основную операцию: ошибка записи
/// логируется, а ответ пользователю формируется как обычно.
/// </summary>
public sealed partial class AuditService(
    DevPlanDbContext db,
    TimeProvider clock,
    IHttpContextAccessor httpContextAccessor,
    ILogger<AuditService> logger)
{
    public async Task RecordAsync(
        Guid? actorId,
        string action,
        string entityType,
        string? entityId,
        object? before,
        object? after,
        CancellationToken cancellationToken)
    {
        try
        {
            string? actorName = null;
            if (actorId is { } id)
            {
                actorName = await db.Users.AsNoTracking()
                    .Where(user => user.Id == id)
                    .Select(user => user.DisplayName.Length > 0 ? user.DisplayName : user.UserName)
                    .SingleOrDefaultAsync(cancellationToken);
            }

            db.AuditEntries.Add(new AuditEntry
            {
                Id = Guid.NewGuid(),
                OrganizationId = Organization.DefaultId,
                ActorId = actorId,
                ActorName = actorName,
                Action = action,
                EntityType = entityType,
                EntityId = entityId,
                Before = Serialize(before),
                After = Serialize(after),
                Ip = ResolveIp(),
                CreatedAt = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(logger, action, entityType, exception);
        }
    }

    private string? ResolveIp()
    {
        var context = httpContextAccessor.HttpContext;
        if (context is null)
        {
            return null;
        }

        var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            return forwarded.Split(',')[0].Trim();
        }

        return context.Connection.RemoteIpAddress?.ToString();
    }

    private static string? Serialize(object? value) =>
        value is null ? null : JsonSerializer.Serialize(value);

    [LoggerMessage(LogLevel.Warning, "Не удалось записать аудит {Action} для {EntityType}")]
    private static partial void LogFailed(ILogger logger, string action, string entityType, Exception exception);
}
