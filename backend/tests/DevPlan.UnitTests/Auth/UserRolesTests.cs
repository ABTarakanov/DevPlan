using DevPlan.Api.Auth;
using DevPlan.Domain.Users;

namespace DevPlan.UnitTests.Auth;

public sealed class UserRolesTests
{
    [Fact]
    public void Highest_role_wins()
    {
        Assert.Equal(UserRole.Admin, UserRoles.FromRoleNames(["Developer", "Admin"]));
        Assert.Equal(UserRole.Manager, UserRoles.FromRoleNames(["Viewer", "Manager"]));
        Assert.Equal(UserRole.TechLead, UserRoles.FromRoleNames(["TechLead", "Developer"]));
    }

    [Fact]
    public void Unknown_or_empty_roles_fall_back_to_viewer()
    {
        Assert.Equal(UserRole.Viewer, UserRoles.FromRoleNames([]));
        Assert.Equal(UserRole.Viewer, UserRoles.FromRoleNames(["Unknown"]));
    }
}
