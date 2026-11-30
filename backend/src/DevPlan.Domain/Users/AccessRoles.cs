namespace DevPlan.Domain.Users;

/// <summary>
/// Роли доступа (стадия 00). Идентификаторы фиксированы: на них ссылается сид миграции,
/// поэтому роли не пересоздаются при каждом запуске.
/// </summary>
public static class AccessRoles
{
    public const string Admin = "Admin";

    public const string Manager = "Manager";

    public const string TechLead = "TechLead";

    public const string Developer = "Developer";

    public const string Viewer = "Viewer";

    public const string Default = Developer;

    public static readonly Guid AdminId = new("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c01");

    public static readonly Guid ManagerId = new("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c02");

    public static readonly Guid TechLeadId = new("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c03");

    public static readonly Guid DeveloperId = new("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c04");

    public static readonly Guid ViewerId = new("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c05");

    public static IReadOnlyList<(Guid Id, string Name)> All { get; } =
    [
        (AdminId, Admin),
        (ManagerId, Manager),
        (TechLeadId, TechLead),
        (DeveloperId, Developer),
        (ViewerId, Viewer),
    ];

    public static bool IsKnown(string role) =>
        All.Any(item => string.Equals(item.Name, role, StringComparison.Ordinal));
}
