using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

public sealed class AgentScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void First_cycle_always_scans()
    {
        Assert.True(AgentApplication.IsScanDue(null, Now, 300));
    }

    [Fact]
    public void Scan_waits_for_the_server_interval()
    {
        Assert.False(AgentApplication.IsScanDue(Now.AddSeconds(-299), Now, 300));
        Assert.True(AgentApplication.IsScanDue(Now.AddSeconds(-300), Now, 300));
        Assert.True(AgentApplication.IsScanDue(Now.AddSeconds(-301), Now, 300));
    }

    [Fact]
    public void Invalid_interval_falls_back_to_one_second()
    {
        Assert.True(AgentApplication.IsScanDue(Now.AddSeconds(-1), Now, 0));
    }
}
