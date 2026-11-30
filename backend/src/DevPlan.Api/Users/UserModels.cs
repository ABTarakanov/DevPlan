using System.ComponentModel.DataAnnotations;
using DevPlan.Domain.Users;

namespace DevPlan.Api.Users;

/// <summary>Пользователь в списке администратора.</summary>
public sealed record UserListItem(
    Guid Id,
    string UserName,
    string DisplayName,
    UserRole Role,
    bool IsBlocked,
    bool TwoFactorEnabled,
    DateTimeOffset? LockedOutUntil);

/// <summary>Создание пользователя администратором.</summary>
public sealed record CreateUserRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(64)]
    public required string UserName { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(AppUser.DisplayNameMaxLength)]
    public required string DisplayName { get; init; }

    public required UserRole Role { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(256)]
    public required string Password { get; init; }

    [MaxLength(AppUser.TimeZoneMaxLength)]
    public string? TimeZone { get; init; }
}
