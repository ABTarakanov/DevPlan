using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

/// <summary>Синтетические журналы для проверки расчёта без чтения реальных промптов.</summary>
internal static class TestJournal
{
    public static readonly RepositoryConfig Repository = new()
    {
        Path = @"C:\Projects\TestRepo",
        ProjectKey = "test",
        RepositoryUrl = "https://example.test/test.git",
    };

    public static JournalRecord Prompt(string session, string time, string branch = "stage/01-test", string? uuid = null) =>
        new(session, DateTimeOffset.Parse(time), branch, true, false, uuid ?? Guid.NewGuid().ToString(), 0, [], null, Repository);

    public static JournalRecord Event(
        string session,
        string time,
        string branch = "stage/01-test",
        int tools = 0,
        string model = "model-a",
        string? uuid = null) =>
        new(session, DateTimeOffset.Parse(time), branch, false, false, uuid ?? Guid.NewGuid().ToString(), tools, tools > 0 ? ["Read"] : [], model, Repository);

    public static TokenRecord Token(
        string session,
        string time,
        long output,
        bool subagent = false,
        string branch = "stage/01-test",
        string model = "model-a",
        string? key = null) =>
        new(session, DateTimeOffset.Parse(time), branch, subagent, model, new TokenTotals(10, output, 20, 30), key ?? $"{session}:{time}:{output}");
}
