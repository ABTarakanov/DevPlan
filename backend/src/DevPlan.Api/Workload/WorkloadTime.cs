namespace DevPlan.Api.Workload;

/// <summary>
/// Перевод времени в местную дату сотрудника. Часовой пояс хранится в IANA; если он неизвестен,
/// используется UTC, чтобы экран не падал из-за одной неверной настройки.
/// </summary>
public static class WorkloadTime
{
    private static readonly TimeZoneInfo Fallback = TimeZoneInfo.Utc;

    public static TimeZoneInfo Resolve(string? timeZone)
    {
        if (string.IsNullOrWhiteSpace(timeZone))
        {
            return Fallback;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return Fallback;
        }
        catch (InvalidTimeZoneException)
        {
            return Fallback;
        }
    }

    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, timeZone).DateTime);

    public static DateOnly Today(DateTimeOffset now, TimeZoneInfo timeZone) =>
        LocalDate(now, timeZone);

    public static DateTimeOffset StartOfDayUtc(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, timeZone), TimeSpan.Zero);
    }

    public static IEnumerable<DateOnly> Dates(DateOnly from, DateOnly to)
    {
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            yield return date;
        }
    }
}
