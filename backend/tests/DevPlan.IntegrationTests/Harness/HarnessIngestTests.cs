using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Harness;

/// <summary>Регистрация агента, конфигурация, приём батчей и идемпотентность.</summary>
public sealed class HarnessIngestTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string SessionId = "session-01";
    private const string ProjectKey = "accounting";
    private const string RepoUrl = "https://git.example.test/accounting.git";

    [Fact]
    public async Task Enroll_config_and_revoke()
    {
        var admin = await AdminAsync();
        var code = await CreateCodeAsync(admin);
        using var agent = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        using var enroll = await agent.PostAsJsonAsync("/ingest/v1/enroll", new
        {
            enrollment_token = code,
            machine_id = "machine-1",
            machine_name = "DESKTOP-1",
            os = "Windows 11",
            agent_version = "0.1.0",
            timezone = "Europe/Moscow",
        }, Ct);
        AssertStatus(HttpStatusCode.Created, enroll);
        var enrolled = await enroll.JsonAsync();
        var token = enrolled.GetProperty("agent_token").GetString();
        Assert.StartsWith("dp_agent_", token, StringComparison.Ordinal);
        Assert.Equal("0.1.0", enrolled.GetProperty("config").GetProperty("min_agent_version").GetString());

        agent.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var config = await agent.GetAsync("/ingest/v1/config", Ct);
        AssertStatus(HttpStatusCode.OK, config);
        Assert.Equal(60, (await config.JsonAsync()).GetProperty("heartbeat_interval_seconds").GetInt32());

        var agentId = enrolled.GetProperty("agent_id").GetGuid();
        using var revoke = await admin.PostApiAsync($"/api/v1/agents/{agentId}/revoke");
        AssertStatus(HttpStatusCode.NoContent, revoke);

        using var after = await agent.GetAsync("/ingest/v1/config", Ct);
        AssertStatus(HttpStatusCode.Unauthorized, after);
    }

    [Fact]
    public async Task Batch_is_idempotent_and_session_revision_replaces_turns()
    {
        var (agent, token) = await EnrolledAgentAsync();
        var batch = Batch("batch-1", Snapshot(revision: 1, endedAt: "2026-12-01T10:10:00Z"));
        using var first = await PostBatchAsync(agent, token, batch);
        AssertStatus(HttpStatusCode.Accepted, first);
        Assert.Equal(2, (await first.JsonAsync()).GetProperty("accepted").GetInt32());

        using var repeat = await PostBatchAsync(agent, token, batch);
        var repeatBody = await repeat.JsonAsync();
        Assert.Equal(2, repeatBody.GetProperty("accepted").GetInt32());
        Assert.Equal(0, repeatBody.GetProperty("duplicates").GetInt32());

        var duplicateBatch = JsonNode.Parse(JsonSerializer.Serialize(batch))!.AsObject();
        duplicateBatch["batch_id"] = "batch-1b";
        var duplicateRequest = new HttpRequestMessage(HttpMethod.Post, "/ingest/v1/batches")
        {
            Content = new StringContent(duplicateBatch.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        duplicateRequest.Headers.Authorization = new("Bearer", token);
        using var sameEvents = await agent.SendAsync(duplicateRequest, Ct);
        Assert.Equal(2, (await sameEvents.JsonAsync()).GetProperty("duplicates").GetInt32());

        using var newer = await PostBatchAsync(
            agent, token, Batch("batch-2", Snapshot(revision: 2, endedAt: "2026-12-01T10:20:00Z")));
        AssertStatus(HttpStatusCode.Accepted, newer);
        Assert.Equal(2, (await newer.JsonAsync()).GetProperty("accepted").GetInt32());

        using var old = await PostBatchAsync(
            agent, token, Batch("batch-3", Snapshot(revision: 1, endedAt: "2026-12-01T10:10:00Z")));
        Assert.Equal(1, (await old.JsonAsync()).GetProperty("duplicates").GetInt32());

        var (sessions, turns, revision) = await Factory.WithDatabaseAsync(async db =>
        {
            var session = await db.WorkSessions.Include(s => s.Turns).SingleAsync();
            return (await db.WorkSessions.CountAsync(), await db.WorkTurns.CountAsync(), session.Revision);
        });
        Assert.Equal(1, sessions);
        Assert.Equal(1, turns);
        Assert.Equal(2, revision);

        using var reconciliation = await agent.GetAsync(
            "/ingest/v1/reconciliation?branch=stage/01-harness&from=2026-12-01&to=2026-12-01", Ct);
        AssertStatus(HttpStatusCode.OK, reconciliation);
        var total = await reconciliation.JsonAsync();
        Assert.Equal(1, total.GetProperty("turns").GetInt32());
        Assert.Equal(160, total.GetProperty("tokens").GetProperty("output").GetInt32() +
                        total.GetProperty("tokens").GetProperty("input").GetInt32() +
                        total.GetProperty("tokens").GetProperty("cache_creation").GetInt32() +
                        total.GetProperty("tokens").GetProperty("cache_read").GetInt32());
    }

    [Fact]
    public async Task Commit_is_deduplicated_by_project_and_sha()
    {
        var (agent, token) = await EnrolledAgentAsync();
        var commit = new
        {
            type = "commit.created",
            event_id = Guid.NewGuid().ToString(),
            occurred_at = "2026-12-01T10:00:00Z",
            payload = new
            {
                sha = "56df80e9a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6",
                short_sha = "56df80e",
                project_key = ProjectKey,
                repository_url = RepoUrl,
                branch = "stage/01-harness",
                committed_at = "2026-12-01T09:59:00Z",
                author_email = "dev@example.test",
                subject = "stage 01",
                files_changed = 3,
                insertions = 10,
                deletions = 2,
            },
        };
        var batch = new
        {
            schema_version = "1.0",
            batch_id = "commit-batch",
            agent_id = Guid.Empty,
            sent_at = "2026-12-01T10:00:01Z",
            events = new[] { commit },
        };
        using var first = await PostBatchAsync(agent, token, batch);
        AssertStatus(HttpStatusCode.Accepted, first);
        Assert.Equal(1, (await first.JsonAsync()).GetProperty("accepted").GetInt32());

        using var repeat = await PostBatchAsync(agent, token, new
        {
            schema_version = "1.0",
            batch_id = "commit-batch-2",
            agent_id = Guid.Empty,
            sent_at = "2026-12-01T10:00:02Z",
            events = new[] { commit },
        });
        Assert.Equal(1, (await repeat.JsonAsync()).GetProperty("duplicates").GetInt32());
        Assert.Equal(1, await Factory.WithDatabaseAsync(db => db.Commits.CountAsync()));
    }

    [Fact]
    public async Task Invalid_snapshot_is_rejected_without_writing_session()
    {
        var (agent, token) = await EnrolledAgentAsync();
        var batch = Batch("invalid", Snapshot(revision: 1, endedAt: "2026-12-01T09:00:00Z"));
        using var response = await PostBatchAsync(agent, token, batch);
        AssertStatus(HttpStatusCode.Accepted, response);
        var body = await response.JsonAsync();
        Assert.Equal(1, body.GetProperty("accepted").GetInt32());
        var rejected = Assert.Single(body.GetProperty("rejected").EnumerateArray());
        Assert.Equal("VALIDATION", rejected.GetProperty("code").GetString());
        Assert.Equal(0, await Factory.WithDatabaseAsync(db => db.WorkSessions.CountAsync()));
    }

    [Fact]
    public async Task Unauthorized_and_schema_errors_have_codes()
    {
        using var anonymous = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
        });
        using var unauthorized = await anonymous.GetAsync("/ingest/v1/config", Ct);
        AssertStatus(HttpStatusCode.Unauthorized, unauthorized);

        var (agent, token) = await EnrolledAgentAsync();
        using var badSchema = await PostBatchAsync(agent, token, new
        {
            schema_version = "9.0",
            batch_id = "bad-schema",
            agent_id = Guid.Empty,
            sent_at = "2026-12-01T10:00:00Z",
            events = Array.Empty<object>(),
        });
        AssertStatus(HttpStatusCode.UnprocessableEntity, badSchema);
        Assert.Equal("SCHEMA_UNSUPPORTED", (await badSchema.JsonAsync()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Developer_sees_own_agents_only_and_cannot_revoke()
    {
        await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        using var developer = Factory.CreateBrowser();
        await developer.SignInWithTwoFactorAsync(Factory, "developer");
        using var codeResponse = await developer.PostApiAsync("/api/v1/agents/enrollment-codes", new { });
        AssertStatus(HttpStatusCode.OK, codeResponse);
        var code = (await codeResponse.JsonAsync()).GetProperty("code").GetString()!;

        using var agent = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
        });
        using var enroll = await agent.PostAsJsonAsync("/ingest/v1/enroll", new
        {
            enrollment_token = code,
            machine_id = "dev-machine",
            machine_name = "DEV",
            os = "Windows",
            agent_version = "0.1.0",
            timezone = "Europe/Moscow",
        }, Ct);
        AssertStatus(HttpStatusCode.Created, enroll);
        var agentId = (await enroll.JsonAsync()).GetProperty("agent_id").GetGuid();

        using var list = await developer.GetApiAsync("/api/v1/agents");
        AssertStatus(HttpStatusCode.OK, list);
        var items = (await list.JsonAsync()).EnumerateArray().ToList();
        Assert.Single(items);
        Assert.Equal(agentId, items[0].GetProperty("id").GetGuid());

        using var revoke = await developer.PostApiAsync($"/api/v1/agents/{agentId}/revoke");
        AssertStatus(HttpStatusCode.Forbidden, revoke);
    }

    private async Task<HttpClient> AdminAsync()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        return admin;
    }

    private static async Task<string> CreateCodeAsync(HttpClient admin)
    {
        using var response = await admin.PostApiAsync("/api/v1/agents/enrollment-codes", new { });
        AssertStatus(HttpStatusCode.OK, response);
        return (await response.JsonAsync()).GetProperty("code").GetString()!;
    }

    private async Task<(HttpClient Agent, string Token)> EnrolledAgentAsync()
    {
        var admin = await AdminAsync();
        var code = await CreateCodeAsync(admin);
        var agent = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
        });
        using var enroll = await agent.PostAsJsonAsync("/ingest/v1/enroll", new
        {
            enrollment_token = code,
            machine_id = Guid.NewGuid().ToString(),
            machine_name = "DESKTOP",
            os = "Windows",
            agent_version = "0.1.0",
            timezone = "Europe/Moscow",
        }, Ct);
        AssertStatus(HttpStatusCode.Created, enroll);
        var token = (await enroll.JsonAsync()).GetProperty("agent_token").GetString()!;
        agent.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return (agent, token);
    }

    private static object Batch(string batchId, object snapshot) => new
    {
        schema_version = "1.0",
        batch_id = batchId,
        agent_id = Guid.Empty,
        sent_at = "2026-12-01T10:10:01Z",
        events = new object[]
        {
            new
            {
                type = "agent.heartbeat",
                event_id = Guid.NewGuid().ToString(),
                occurred_at = "2026-12-01T10:10:00Z",
                payload = new { agent_version = "0.1.0", status = "active", queue_size = 0, clock_skew_ms = 0 },
            },
            snapshot,
        },
    };

    private static object Snapshot(int revision, string endedAt) => new
    {
        type = "session.snapshot",
        event_id = Guid.NewGuid().ToString(),
        occurred_at = endedAt,
        payload = new
        {
            session_id = SessionId,
            external_session_id = SessionId,
            project_key = ProjectKey,
            repository_url = RepoUrl,
            started_at = "2026-12-01T10:00:00Z",
            ended_at = endedAt,
            timezone = "Europe/Moscow",
            revision,
            is_final = false,
            agent_version = "0.1.0",
            totals = new
            {
                turns = 1,
                active_seconds = 60.0,
                wait_seconds = 0.0,
                break_seconds = 0.0,
                tokens = new { input = 10, output = 100, cache_creation = 20, cache_read = 30 },
                subagent_tokens = new { input = 0, output = 0, cache_creation = 0, cache_read = 0 },
            },
            models = new[]
            {
                new { model = "model-a", turns = 1, tokens = new { input = 10, output = 100, cache_creation = 20, cache_read = 30 } },
            },
            branch_tokens = new[]
            {
                new
                {
                    branch = "stage/01-harness",
                    tokens = new { input = 10, output = 100, cache_creation = 20, cache_read = 30 },
                    subagent_tokens = new { input = 0, output = 0, cache_creation = 0, cache_read = 0 },
                },
            },
            turns = new[]
            {
                new
                {
                    turn_id = "turn-1",
                    seq = 1,
                    started_at = "2026-12-01T10:00:00Z",
                    ended_at = endedAt,
                    branch = "stage/01-harness",
                    stage_key = "01",
                    model = "model-a",
                    is_subagent = false,
                    active_seconds = 60.0,
                    wait_seconds = 0.0,
                    break_seconds = 0.0,
                    tokens = new { input = 10, output = 100, cache_creation = 20, cache_read = 30 },
                    tool_calls = 1,
                    tool_names = new[] { "Read" },
                },
            },
        },
    };

    private static async Task<HttpResponseMessage> PostBatchAsync(
        HttpClient agent, string token, object batch)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/ingest/v1/batches")
        {
            Content = JsonContent.Create(batch),
        };
        request.Headers.Authorization = new("Bearer", token);
        return await agent.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
