namespace DevPlan.Domain.Users;

/// <summary>
/// Роли DevPlan. Имена совпадают с ролями Identity и строками API; порядок перечисления —
/// приоритет, если у пользователя несколько ролей.
/// </summary>
public enum UserRole
{
    Admin,
    Manager,
    TechLead,
    Developer,
    Viewer,
}
