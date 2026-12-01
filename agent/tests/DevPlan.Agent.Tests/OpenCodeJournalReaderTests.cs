using System.Text.Json;
using DevPlan.Agent;
using Microsoft.Data.Sqlite;

namespace DevPlan.Agent.Tests;

public sealed class OpenCodeJournalReaderTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "devplan-opencode-tests-" + Guid.NewGuid());
    private readonly string dbPath;
    private readonly string repo;

    public OpenCodeJournalReaderTests()
    {
        Directory.CreateDirectory(root);
        repo = Path.Combine(root, "repo");
        Directory.CreateDirectory(repo);
        dbPath = Path.Combine(root, "opencode.db");
    }

    [Fact]
    public void Reads_sessions_tokens_and_subagents_only_for_configured_repository()
    {
        using (var connection = new SqliteConnection($"Data Source={dbPath}"))
        {
            connection.Open();
            Execute(connection, """
                create table project(id text primary key, worktree text not null);
                create table session_v2(
                    id text primary key,
                    project_id text not null,
                    parent_id text,
                    directory text not null,
                    time_created integer not null);
                create table session_message(
                    id text primary key,
                    session_id text not null,
                    type text not null,
                    seq integer not null,
                    time_created integer not null,
                    data text not null);
                create table session_part(
                    message_id text not null,
                    session_id text not null,
                    ordinal integer not null,
                    type text not null,
                    data text not null,
                    primary key(message_id, ordinal));
                """);

            Insert(connection, "project", ("id", "p1"), ("worktree", repo));
            Insert(connection, "project", ("id", "p2"), ("worktree", Path.Combine(root, "other")));
            Insert(connection, "session_v2", ("id", "ses_parent"), ("project_id", "p1"),
                ("directory", repo), ("time_created", 900));
            Insert(connection, "session_v2", ("id", "ses_child"), ("project_id", "p1"),
                ("parent_id", "ses_parent"), ("directory", repo), ("time_created", 1200));
            Insert(connection, "session_v2", ("id", "ses_other"), ("project_id", "p2"),
                ("directory", Path.Combine(root, "other")), ("time_created", 900));

            Insert(connection, "session_message", ("id", "msg_user"), ("session_id", "ses_parent"),
                ("type", "user"), ("seq", 1), ("time_created", 1000),
                ("data", """{"time":{"created":1000},"text":"SECRET_PROMPT","files":[]}"""));
            Insert(connection, "session_message", ("id", "msg_assistant"), ("session_id", "ses_parent"),
                ("type", "assistant"), ("seq", 2), ("time_created", 2000),
                ("data", """{"time":{"created":2000,"completed":2500},"model":{"id":"model-a"},"tokens":{"input":10,"output":20,"cache":{"read":30,"write":5}}}"""));
            Insert(connection, "session_message", ("id", "msg_sub"), ("session_id", "ses_child"),
                ("type", "assistant"), ("seq", 1), ("time_created", 1500),
                ("data", """{"time":{"created":1500,"completed":1800},"model":{"id":"model-sub"},"tokens":{"input":1,"output":2,"cache":{"read":3,"write":4}}}"""));
            Insert(connection, "session_message", ("id", "msg_other"), ("session_id", "ses_other"),
                ("type", "user"), ("seq", 1), ("time_created", 900),
                ("data", """{"time":{"created":900},"text":"OTHER","files":[]}"""));

            Insert(connection, "session_part", ("message_id", "msg_assistant"), ("session_id", "ses_parent"),
                ("ordinal", 0), ("type", "tool"), ("data", """{"type":"tool","name":"read"}"""));
            Insert(connection, "session_part", ("message_id", "msg_assistant"), ("session_id", "ses_parent"),
                ("ordinal", 1), ("type", "tool"), ("data", """{"type":"tool","name":"shell"}"""));
        }

        var config = new AgentConfig
        {
            OpenCodeDb = dbPath,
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

        var scan = new OpenCodeJournalReader(config, new FixedBranchResolver("stage/01-test"))
            .Scan(TestContext.Current.CancellationToken);

        Assert.Equal(2, scan.FilesRead);
        Assert.Equal(2, scan.Records.Count);
        Assert.Equal(1, scan.Records.Count(record => record.IsHumanPrompt));
        Assert.Equal("stage/01-test", scan.Records.First(record => record.IsHumanPrompt).Branch);
        Assert.Equal(2, scan.Records.Sum(record => record.ToolCalls));
        Assert.Equal(["read", "shell"], scan.Records.SelectMany(record => record.ToolNames).Order());

        Assert.Equal(2, scan.Tokens.Count);
        var parent = scan.Tokens.Single(token => !token.IsSubagent);
        Assert.Equal("model-a", parent.Model);
        Assert.Equal(new TokenTotals(10, 20, 5, 30), parent.Tokens);
        var child = scan.Tokens.Single(token => token.IsSubagent);
        Assert.Equal("ses_parent", child.SessionId);
        Assert.Equal("model-sub", child.Model);
        Assert.DoesNotContain("SECRET_PROMPT", JsonSerializer.Serialize(scan.Records, IngestJson.Options));

        var report = new UsageCalculator().Calculate(scan);
        var session = Assert.Single(report.Sessions);
        Assert.Single(session.Turns);
        Assert.Equal(75, session.Tokens.Total);
        Assert.Equal(["model-a", "model-sub"], session.Models.Select(model => model.Model).Order());
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void Insert(SqliteConnection connection, string table, params (string Column, object Value)[] values)
    {
        using var command = connection.CreateCommand();
        var columns = string.Join(", ", values.Select(value => value.Column));
        var parameters = string.Join(", ", values.Select((_, index) => $"$p{index}"));
        command.CommandText = $"insert into {table} ({columns}) values ({parameters})";
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters.AddWithValue($"$p{i}", values[i].Value);
        }

        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // Временные файлы могли остаться — тест не должен из-за этого падать.
        }
    }

    private sealed class FixedBranchResolver(string branch) : IGitBranchResolver
    {
        public string? BranchAt(string directory, DateTimeOffset at) => branch;
    }
}
