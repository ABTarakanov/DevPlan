using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

public sealed class UsageCalculatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T15:00:00Z");

    [Fact]
    public void Builds_turns_and_classifies_gaps()
    {
        var scan = new JournalScan();
        scan.Records.AddRange(
        [
            TestJournal.Prompt("s1", "2026-12-01T10:00:00Z"),
            TestJournal.Event("s1", "2026-12-01T10:01:00Z"),
            TestJournal.Event("s1", "2026-12-01T10:02:00Z"),
            TestJournal.Prompt("s1", "2026-12-01T10:10:00Z"),
            TestJournal.Event("s1", "2026-12-01T10:11:00Z"),
            TestJournal.Event("s1", "2026-12-01T10:40:00Z"),
            TestJournal.Prompt("s1", "2026-12-01T11:20:00Z"),
            TestJournal.Event("s1", "2026-12-01T11:21:00Z"),
        ]);

        var session = Assert.Single(new UsageCalculator(clock: new FixedClock(Now)).Calculate(scan).Sessions);

        Assert.Equal(3, session.Turns.Count);
        Assert.Equal(240, session.ActiveSeconds, 3);
        Assert.Equal(2220, session.WaitSeconds, 3);
        Assert.Equal(2400, session.BreakSeconds, 3);
        Assert.True(session.IsFinal);
        Assert.Equal(3, session.Turns.Select(t => t.Seq).Distinct().Count());
        Assert.Equal("01", session.Turns[0].StageKey);
    }

    [Fact]
    public void Deduplicates_token_usage_by_message_and_takes_max_output()
    {
        var scan = new JournalScan();
        scan.Records.Add(TestJournal.Prompt("s1", "2026-12-01T10:00:00Z"));
        scan.Records.Add(TestJournal.Event("s1", "2026-12-01T10:01:00Z"));
        scan.Tokens.Add(TestJournal.Token("s1", "2026-12-01T10:01:00Z", 100, key: "m1|r1"));
        scan.Tokens.Add(TestJournal.Token("s1", "2026-12-01T10:01:00Z", 150, key: "m1|r1"));
        scan.Tokens.Add(TestJournal.Token("s1", "2026-12-01T10:02:00Z", 200, subagent: true, key: "m2|r2"));

        var report = new UsageCalculator(clock: new FixedClock(Now)).Calculate(scan);
        var session = Assert.Single(report.Sessions);

        Assert.Equal(10 + 10, session.Tokens.Input);
        Assert.Equal(150 + 200, session.Tokens.Output);
        Assert.Equal(200, session.SubagentTokens.Output);
        Assert.Equal(470, report.Branches["stage/01-test"].Tokens.Total);
    }

    [Fact]
    public void Gap_between_turns_belongs_to_the_branch_of_the_following_turn()
    {
        var scan = new JournalScan();
        scan.Records.Add(TestJournal.Prompt("s1", "2026-12-01T10:00:00Z", branch: "stage/01-a"));
        scan.Records.Add(TestJournal.Event("s1", "2026-12-01T10:01:00Z", branch: "stage/01-a"));
        scan.Records.Add(TestJournal.Prompt("s1", "2026-12-01T10:10:00Z", branch: "fix/other"));
        scan.Records.Add(TestJournal.Event("s1", "2026-12-01T10:11:00Z", branch: "fix/other"));

        var report = new UsageCalculator(clock: new FixedClock(Now)).Calculate(scan);

        Assert.Equal(540, report.Branches["fix/other"].Gaps.Single().WaitSeconds, 3);
        Assert.Empty(report.Branches["stage/01-a"].Gaps);
    }

    [Fact]
    public void Same_timestamp_non_prompt_event_extends_previous_turn_before_next_prompt()
    {
        var scan = new JournalScan();
        scan.Records.Add(TestJournal.Prompt("s1", "2026-12-01T10:00:00Z"));
        scan.Records.Add(TestJournal.Event("s1", "2026-12-01T10:01:00Z"));
        scan.Records.Add(TestJournal.Event("s1", "2026-12-01T10:10:00Z"));
        scan.Records.Add(TestJournal.Prompt("s1", "2026-12-01T10:10:00Z"));

        var session = Assert.Single(new UsageCalculator(clock: new FixedClock(Now)).Calculate(scan).Sessions);

        Assert.Equal(2, session.Turns.Count);
        Assert.Equal(60, session.Turns[0].ActiveSeconds, 3);
        Assert.Equal(540, session.Turns[0].WaitSeconds, 3);
        Assert.Empty(session.Gaps);
    }

    [Fact]
    public void Turn_without_assistant_model_gets_unknown()
    {
        var scan = new JournalScan();
        scan.Records.Add(TestJournal.Prompt("s1", "2026-12-01T10:00:00Z"));
        scan.Records.Add(TestJournal.Event("s1", "2026-12-01T10:01:00Z", model: ""));

        var session = Assert.Single(new UsageCalculator(clock: new FixedClock(Now)).Calculate(scan).Sessions);

        Assert.Equal("unknown", session.Turns.Single().Model);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
