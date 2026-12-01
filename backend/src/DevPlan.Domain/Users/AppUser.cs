using Microsoft.AspNetCore.Identity;

namespace DevPlan.Domain.Users;

/// <summary>
/// Пользователь DevPlan: логин Identity, отображаемое имя, организация, часовой пояс и признак блокировки.
/// Блокировка — отдельный флаг: Identity блокирует вход после серии неудач, а администратор блокирует
/// учётную запись целиком.
/// </summary>
public class AppUser : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 200;

    public const int TimeZoneMaxLength = 64;

    public const int DefaultCapacityMinutesPerDay = 480;

    public string DisplayName { get; set; } = "";

    public bool IsBlocked { get; set; }

    public Guid OrganizationId { get; set; }

    /// <summary>Часовой пояс пользователя в формате IANA; влияет на дневные агрегаты.</summary>
    public string TimeZone { get; set; } = "Europe/Moscow";

    /// <summary>Доступные минуты в рабочий день; из них считается ёмкость и загрузка.</summary>
    public int CapacityMinutesPerDay { get; set; } = DefaultCapacityMinutesPerDay;
}
