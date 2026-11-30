using Microsoft.AspNetCore.Identity;

namespace DevPlan.Domain.Users;

/// <summary>Роль Identity; имена и идентификаторы задаёт <see cref="AccessRoles"/>.</summary>
public class AppRole : IdentityRole<Guid>;
