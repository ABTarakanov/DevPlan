using DevPlan.Api.Workload;
using DevPlan.Domain.Workload;

namespace DevPlan.UnitTests.Workload;

public sealed class WorkloadMathTests
{
    [Fact]
    public void Capacity_counts_only_workdays_and_subtracts_absence()
    {
        var monday = new DateOnly(2026, 11, 30);
        var saturday = new DateOnly(2026, 12, 5);
        Assert.Equal(480, WorkloadMath.CapacityFor(monday, 480));
        Assert.Equal(0, WorkloadMath.CapacityFor(saturday, 480));

        var fullDay = new Absence { MinutesPerDay = null };
        var halfDay = new Absence { MinutesPerDay = 240 };
        Assert.Equal(480, WorkloadMath.AbsenceMinutesFor(fullDay, 480));
        Assert.Equal(240, WorkloadMath.AbsenceMinutesFor(halfDay, 480));
        Assert.Equal(0, WorkloadMath.AbsenceMinutesFor(null, 480));
    }

    [Fact]
    public void Load_and_ai_share_use_busy_minutes_and_allow_over_hundred()
    {
        Assert.Equal(50m, WorkloadMath.LoadPercent(240, 480));
        Assert.Equal(150m, WorkloadMath.LoadPercent(720, 480));
        Assert.Null(WorkloadMath.LoadPercent(120, 0));
        Assert.Equal(33.33m, WorkloadMath.AiSharePercent(120, 360));
        Assert.Null(WorkloadMath.AiSharePercent(0, 0));
    }

    [Fact]
    public void Presence_uses_five_and_thirty_minute_windows()
    {
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            WorkloadPresence.Online,
            WorkloadMath.Presence(now.AddMinutes(-5), now, null));
        Assert.Equal(
            WorkloadPresence.Idle,
            WorkloadMath.Presence(now.AddMinutes(-5.5), now, null));
        Assert.Equal(
            WorkloadPresence.Idle,
            WorkloadMath.Presence(now.AddMinutes(-30), now, null));
        Assert.Equal(
            WorkloadPresence.Offline,
            WorkloadMath.Presence(now.AddMinutes(-31), now, null));
        Assert.Equal(
            WorkloadPresence.Offline,
            WorkloadMath.Presence(null, now, null));
        Assert.Equal(
            WorkloadPresence.Absent,
            WorkloadMath.Presence(now, now, new Absence()));
    }

    [Fact]
    public void Own_entry_is_editable_only_within_seven_days()
    {
        var today = new DateOnly(2026, 12, 1);
        var actor = Guid.NewGuid();
        Assert.True(WorkloadMath.CanEditManualEntry(today.AddDays(-7), today, actor, actor, false));
        Assert.False(WorkloadMath.CanEditManualEntry(today.AddDays(-8), today, actor, actor, false));
        Assert.True(WorkloadMath.CanEditManualEntry(today.AddDays(-30), today, actor, actor, true));
        Assert.False(WorkloadMath.CanEditManualEntry(today, today, actor, Guid.NewGuid(), false));
    }
}
