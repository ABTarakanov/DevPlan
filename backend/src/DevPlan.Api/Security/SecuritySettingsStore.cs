using DevPlan.Domain.Security;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Security;

/// <summary>
/// Чтение и смена настроек доступа. Читается из базы на каждой проверке, без кеша: одна строка по ключу, а консольная
/// команда — отдельный процесс, и обратное включение второго фактора должно действовать сразу.
/// </summary>
public sealed class SecuritySettingsStore(DevPlanDbContext db, TimeProvider clock)
{
    /// <summary>Смена настроек: одновременные смены выполняются по очереди, история не расходится со значением.</summary>
    private const string ChangeLock = "security-settings:change";

    /// <summary>Второй фактор при входе обязателен. Строки нет — по умолчанию нет.</summary>
    public async Task<bool> IsTwoFactorRequiredAsync(CancellationToken cancellationToken) =>
        await db.Set<SecuritySetting>()
            .Where(s => s.Id == SecuritySetting.SingletonId)
            .Select(s => (bool?)s.TwoFactorRequired)
            .SingleOrDefaultAsync(cancellationToken) ?? false;

    /// <summary>
    /// Сессия без второго фактора (<c>amr=pwd</c>: вход по паролю при выключенном факторе или шаг подключения фактора),
    /// выданная в <paramref name="issuedUtc"/>, ещё действует: второй фактор не включали после её выдачи. Включили — такие
    /// сессии закрываются насовсем, повторное выключение их не оживляет. Сессия шага подключения, выданная при включённом
    /// факторе, остаётся (данные ей закрывает политика <c>FullAccess</c>). <c>issuedUtc</c> в cookie — с точностью до
    /// секунды, поэтому выданная в ту же секунду, что и включение, считается выданной до него.
    /// </summary>
    public async Task<bool> IsPasswordSessionValidAsync(DateTimeOffset? issuedUtc, CancellationToken cancellationToken)
    {
        if (issuedUtc is null)
        {
            return false;
        }

        var lastTurnedOn = await db.Set<SecuritySettingChange>()
            .Where(c => c.Setting == SecuritySettingChange.TwoFactorRequiredSetting && c.ToValue)
            .MaxAsync(c => (DateTimeOffset?)c.ChangedAt, cancellationToken);
        return lastTurnedOn is null || issuedUtc.Value > lastTurnedOn.Value;
    }

    /// <summary>
    /// Включить или выключить второй фактор. Значение изменилось — запись в историю в той же транзакции и <c>true</c>;
    /// уже такое — ничего не пишется, <c>false</c>.
    /// </summary>
    public async Task<bool> SetTwoFactorRequiredAsync(
        bool required, Guid? changedBy, SecuritySettingSource source, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await DatabaseLocks.LockAsync(db, ChangeLock, cancellationToken);

        var setting = await db.Set<SecuritySetting>()
            .SingleOrDefaultAsync(s => s.Id == SecuritySetting.SingletonId, cancellationToken);
        if (setting is null)
        {
            setting = new SecuritySetting { Id = SecuritySetting.SingletonId, TwoFactorRequired = false };
            db.Add(setting);
        }

        var before = setting.TwoFactorRequired;
        if (before == required && db.Entry(setting).State != EntityState.Added)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        setting.TwoFactorRequired = required;
        setting.UpdatedAt = now;
        if (before != required)
        {
            db.Add(new SecuritySettingChange
            {
                Id = Guid.CreateVersion7(now),
                ChangedAt = now,
                ChangedBy = changedBy,
                Source = source,
                Setting = SecuritySettingChange.TwoFactorRequiredSetting,
                FromValue = before,
                ToValue = required,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return before != required;
    }
}
