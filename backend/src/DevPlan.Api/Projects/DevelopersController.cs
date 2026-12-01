using DevPlan.Api.Auth;
using DevPlan.Api.Users;
using DevPlan.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Projects;

/// <summary>Сотрудники для выбора ответственного и участников проекта. Доступ — тимлид и выше.</summary>
[ApiController]
[Route("api/v1/developers")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.TechLeadOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class DevelopersController(UserManager<AppUser> userManager) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DeveloperListItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<DeveloperListItem>> List()
    {
        var users = await userManager.Users
            .OrderBy(u => u.DisplayName)
            .ThenBy(u => u.UserName)
            .ToListAsync(HttpContext.RequestAborted);
        var result = new List<DeveloperListItem>(users.Count);
        foreach (var user in users)
        {
            var roles = await userManager.GetRolesAsync(user);
            result.Add(new DeveloperListItem(
                user.Id,
                user.UserName ?? "",
                user.DisplayName,
                UserRoles.FromRoleNames(roles),
                user.IsBlocked));
        }

        return result;
    }
}
