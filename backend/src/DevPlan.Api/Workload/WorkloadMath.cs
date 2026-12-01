using DevPlan.Domain.Users;
using DevPlan.Domain.Workload;

namespace DevPlan.Api.Workload;

/// <summary>
/// Формулы занятости из ТЗ: ёмкость — рабочие дни × минуты в день − отсутствия; занятость —
/// ИИ-активность + ручные часы; загрузка и доля ИИ считаются от занятости. Нулевая ёмкость даёт
/// null, а не деление на ноль.
/// </summary>
public static class WorkloadMath
{
    public const int OnlineWindowMinutes = 5;

    public const int IdleWindowMinutes = 30;

    public static int Minutes(double seconds) =>
        (int)Math.Round(seconds / 60d, MidpointRounding.AwayFromZero);

    public static bool IsWorkday(DateOnly date) =>
        date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday;

    public static int CapacityFor(DateOnly date, int capacityMinutesPerDay) =>
        IsWorkday(date) ? capacityMinutesPerDay : 0;

    public static int AbsenceMinutesFor(Absence? absence, int capacityMinutes) =>
        absence is null ? 0 : Math.Min(capacityMinutes, absence.MinutesPerDay ?? capacityMinutes);

    public static int AvailableMinutes(int capacityMinutes, int busyMinutes) =>
        Math.Max(capacityMinutes - busyMinutes, 0);

    public static decimal? LoadPercent(int busyMinutes, int capacityMinutes) =>
        capacityMinutes <= 0
            ? null
            : decimal.Round(busyMinutes * 100m / capacityMinutes, 2, MidpointRounding.AwayFromZero);

    public static decimal? AiSharePercent(int activeMinutes, int busyMinutes) =>
        busyMinutes <= 0
            ? null
            : decimal.Round(activeMinutes * 100m / busyMinutes, 2, MidpointRounding.AwayFromZero);

    public static WorkloadPresence Presence(
        DateTimeOffset? agentLastSeenAt,
        DateTimeOffset now,
        Absence? absenceToday)
    {
        if (absenceToday is not null)
        {
            return WorkloadPresence.Absent;
        }

        if (agentLastSeenAt is null)
        {
            return WorkloadPresence.Offline;
        }

        var age = now - agentLastSeenAt.Value;
        if (age <= TimeSpan.FromMinutes(OnlineWindowMinutes))
        {
            return WorkloadPresence.Online;
        }

        return age <= TimeSpan.FromMinutes(IdleWindowMinutes)
            ? WorkloadPresence.Idle
            : WorkloadPresence.Offline;
    }

    public static bool CanEditManualEntry(
        DateOnly workDate,
        DateOnly actorToday,
        Guid actorId,
        Guid ownerId,
        bool actorCanManage) =>
        actorCanManage
        || (actorId == ownerId && workDate >= actorToday.AddDays(-ManualTimeEntry.EditWindowDays));
}
