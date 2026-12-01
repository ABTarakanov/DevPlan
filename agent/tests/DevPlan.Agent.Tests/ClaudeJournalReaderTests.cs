using System.Text.Json;
using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

public sealed class ClaudeJournalReaderTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "devplan-agent-tests-" + Guid.NewGuid());
    private readonly string repo = Path.Combine(Path.GetTempPath(), "devplan-agent-repo-" + Guid.NewGuid());

    public ClaudeJournalReaderTests()
    {
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(repo);
    }

    [Fact]
    public void Reads_only_configured_repository_and_extracts_metadata()
    {
        var session = "session-1";
        var records = new List<object>
        {
            new
            {
                type = "user", timestamp = "2026-12-01T10:00:00Z", sessionId = session, uuid = "u1",
                cwd = repo, gitBranch = "stage/01-test", message = new { role = "user", content = "SECRET_PROMPT" },
            },
            new
            {
                type = "assistant", timestamp = "2026-12-01T10:01:00Z", sessionId = session, uuid = "u2",
                cwd = repo, gitBranch = "stage/01-test", requestId = "r1",
                message = new
                {
                    model = "model-a", id = "m1", role = "assistant",
                    content = new object[] { new { type = "tool_use", name = "Read" } },
                    usage = new { input_tokens = 10, output_tokens = 100, cache_creation_input_tokens = 20, cache_read_input_tokens = 30 },
                },
            },
            new
            {
                type = "user", timestamp = "2026-12-01T10:02:00Z", sessionId = session, uuid = "u3",
                cwd = repo, gitBranch = "stage/01-test",
                message = new { role = "user", content = new object[] { new { type = "tool_result" } } },
            },
            new
            {
                type = "user", timestamp = "2026-12-01T10:03:00Z", sessionId = session, uuid = "u4", isMeta = true,
                cwd = repo, gitBranch = "stage/01-test",
                message = new { role = "user", content = new object[] { new { type = "text", text = "meta" } } },
            },
            new
            {
                type = "user", timestamp = "2026-12-01T10:04:00Z", sessionId = session, uuid = "u5",
                cwd = repo + "-other", gitBranch = "stage/01-test",
                message = new { role = "user", content = "другой репозиторий" },
            },
            new
            {
                type = "user", timestamp = "2026-12-01T10:05:00Z", sessionId = session, uuid = "u6",
                cwd = repo, gitBranch = "stage/01-test",
                message = new { role = "user", content = "<local-command-stdout>ok</local-command-stdout>" },
            },
            new
            {
                type = "assistant", timestamp = "2026-12-01T10:06:00Z", sessionId = session, uuid = "u7",
                cwd = repo, gitBranch = "stage/01-test",
                message = new
                {
                    model = "<synthetic>", id = "synthetic", role = "assistant",
                    content = Array.Empty<object>(),
                    usage = new { input_tokens = 1, output_tokens = 1, cache_creation_input_tokens = 1, cache_read_input_tokens = 1 },
                },
            },
        };
        File.WriteAllLines(Path.Combine(root, "main.jsonl"), records.Select(record => JsonSerializer.Serialize(record)));

        var subagent = new
        {
            type = "assistant", timestamp = "2026-12-01T10:01:30Z", sessionId = session, uuid = "s1",
            cwd = repo, gitBranch = "stage/01-test", isSidechain = true,
            message = new
            {
                model = "model-sub", id = "m2", role = "assistant",
                content = Array.Empty<object>(),
                usage = new { input_tokens = 1, output_tokens = 50, cache_creation_input_tokens = 2, cache_read_input_tokens = 3 },
            },
        };
        Directory.CreateDirectory(Path.Combine(root, "subagents"));
        File.WriteAllLines(
            Path.Combine(root, "subagents", "sub.jsonl"),
            [JsonSerializer.Serialize(subagent)]);

        var config = new AgentConfig
        {
            ClaudeProjectsDir = root,
            Repositories =
            [
                new RepositoryConfig
                {
                    Path = repo,
                    ProjectKey = "test",
                    RepositoryUrl = "https://example.test/test.git",
                },
            ],
        };
        var scan = new ClaudeJournalReader(config).Scan(TestContext.Current.CancellationToken);

        Assert.Equal(2, scan.FilesRead);
        Assert.Equal(6, scan.Records.Count);
        Assert.Equal(1, scan.Records.Count(r => r.IsHumanPrompt));
        Assert.Equal("stage/01-test", scan.Records.First(r => r.IsHumanPrompt).Branch);
        Assert.Equal(1, scan.Records.Sum(r => r.ToolCalls));
        Assert.Equal(2, scan.Tokens.Count);
        Assert.Contains(scan.Tokens, t => t.IsSubagent && t.Tokens.Output == 50);
        Assert.DoesNotContain(scan.Tokens, t => t.Model == "<synthetic>");
        Assert.DoesNotContain(scan.Records, r => r.Model == "<synthetic>");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, recursive: true);
            Directory.Delete(repo, recursive: true);
        }
        catch (IOException)
        {
            // Временные файлы могли остаться — тест не должен из-за этого падать.
        }
    }
}
