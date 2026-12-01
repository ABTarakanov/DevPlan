using System.ComponentModel.DataAnnotations;
using DevPlan.Domain.Users;

namespace DevPlan.Api.Auth;

/// <summary>Вход: логин и пароль.</summary>
public sealed record LoginRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(256)]
    public required string UserName { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(256)]
    public required string Password { get; init; }
}

/// <summary>Следующий шаг входа.</summary>
public enum LoginNextStep
{
    /// <summary>Вход завершён.</summary>
    Done,

    /// <summary>Нужен код из приложения-аутентификатора.</summary>
    TwoFactorCode,

    /// <summary>Нужно подключить второй фактор.</summary>
    TwoFactorSetup,
}

public sealed record LoginResponse(LoginNextStep Next);

/// <summary>Текущий пользователь.</summary>
/// <param name="Id">Идентификатор.</param>
/// <param name="UserName">Логин.</param>
/// <param name="DisplayName">Имя для интерфейса.</param>
/// <param name="Role">Роль.</param>
/// <param name="TwoFactorEnabled">Второй фактор подключён.</param>
/// <param name="FullAccess">
/// Данные доступны: вход выполнен с паролем и вторым фактором или второй фактор выключен в настройках.
/// </param>
/// <param name="TwoFactorRequired">Второй фактор при входе обязателен (настройка администратора).</param>
public sealed record CurrentUserResponse(
    Guid Id,
    string UserName,
    string DisplayName,
    UserRole Role,
    bool TwoFactorEnabled,
    bool FullAccess,
    bool TwoFactorRequired);

public sealed record ChangePasswordRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(256)]
    public required string CurrentPassword { get; init; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(256)]
    public required string NewPassword { get; init; }
}

/// <summary>Код приложения-аутентификатора или код восстановления.</summary>
public sealed record TwoFactorCodeRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(64)]
    public required string Code { get; init; }
}

/// <summary>Ключ и адрес <c>otpauth://</c> для подключения приложения.</summary>
public sealed record TwoFactorSetupResponse(string SharedKey, string AuthenticatorUri);

/// <summary>Коды восстановления выдаются один раз.</summary>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>Сколько кодов восстановления осталось.</summary>
public sealed record TwoFactorStatusResponse(int RecoveryCodesLeft);

internal static class UserRoles
{
    private static readonly UserRole[] Priority =
    [
        UserRole.Admin,
        UserRole.Manager,
        UserRole.TechLead,
        UserRole.Developer,
        UserRole.Viewer,
    ];

    public static UserRole FromRoleNames(IEnumerable<string> roles)
    {
        var set = roles.ToHashSet(StringComparer.Ordinal);
        foreach (var role in Priority)
        {
            if (set.Contains(role.ToString()))
            {
                return role;
            }
        }

        return UserRole.Viewer;
    }

    public static string ToRoleName(UserRole role) => role.ToString();
}
