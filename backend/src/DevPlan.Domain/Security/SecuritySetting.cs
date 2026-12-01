namespace DevPlan.Domain.Security;

/// <summary>
/// Настройки доступа на всю систему — одна строка <see cref="SingletonId"/>. Строки нет — действуют значения
/// по умолчанию (второй фактор обязателен). Историю изменений ведёт <see cref="SecuritySettingChange"/>.
/// </summary>
public sealed class SecuritySetting
{
    public static readonly Guid SingletonId = new("6f1d6a4e-2c3b-4f0e-9a51-3d2b7c8e1f00");

    public Guid Id { get; set; }

    /// <summary>Второй фактор при входе обязателен (по умолчанию — да). Выключен — вход по логину и паролю.</summary>
    public bool TwoFactorRequired { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Откуда изменили настройку.</summary>
public enum SecuritySettingSource
{
    /// <summary>Экран «Настройки → Безопасность» (администратор).</summary>
    Interface,

    /// <summary>Консольная команда <c>security two-factor on|off</c>.</summary>
    Console,
}

/// <summary>
/// История настроек доступа: кто (<see cref="ChangedBy"/>; пусто — консоль), когда, откуда, было → стало.
/// Пишется в той же транзакции, что и смена; через API не правится и не удаляется.
/// </summary>
public sealed class SecuritySettingChange
{
    public const int SettingMaxLength = 64;

    public const string TwoFactorRequiredSetting = nameof(SecuritySetting.TwoFactorRequired);

    public Guid Id { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>Кто (<c>users.id</c>); <c>null</c> — консольная команда.</summary>
    public Guid? ChangedBy { get; set; }

    public SecuritySettingSource Source { get; set; }

    public required string Setting { get; set; }

    public bool FromValue { get; set; }

    public bool ToValue { get; set; }
}
