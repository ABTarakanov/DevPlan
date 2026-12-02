using DevPlan.Domain.Metrics;

namespace DevPlan.Api.Metrics;

public sealed record AlertItem(
    Guid Id,
    AlertType Type,
    AlertSeverity Severity,
    string EntityType,
    Guid EntityId,
    string Message,
    AlertStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? AcknowledgedAt,
    Guid? AcknowledgedBy,
    string? AcknowledgedByName,
    DateTimeOffset? ResolvedAt,
    Guid? ResolvedBy,
    string? ResolvedByName,
    string? Link);

public sealed record AlertsResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<AlertItem> Items,
    int Open,
    int Acknowledged,
    int Resolved);
