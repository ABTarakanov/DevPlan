namespace DevPlan.IntegrationTests.Infrastructure;

/// <summary>Реальное время со сдвигом вперёд, который тесты увеличивают (<see cref="ApiFactory.Clock"/>).</summary>
public sealed class TestClock : TimeProvider
{
    private long offsetTicks;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow().AddTicks(Interlocked.Read(ref offsetTicks));

    public void Advance(TimeSpan by) => Interlocked.Add(ref offsetTicks, by.Ticks);
}
