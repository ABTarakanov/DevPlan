using DevPlan.Domain.Audit;

namespace DevPlan.Api.Audit;

/// <summary>Запись аудита для экрана и API.</summary>
public sealed record AuditItem(
    Guid Id,
    DateTimeOffset CreatedAt,
    Guid? ActorId,
    string? ActorName,
    string Action,
    string EntityType,
    string? EntityId,
    string? Before,
    string? After,
    string? Ip);

/// <summary>Страница аудита с фильтрами и общим числом записей.</summary>
public sealed record AuditResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<AuditItem> Items,
    int Page,
    int PageSize,
    int Total);

/// <summary>Параметры фильтра для экрана аудита.</summary>
public sealed record AuditFilter(
    string? Action,
    string? EntityType,
    Guid? ActorId,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Page,
    int PageSize);
