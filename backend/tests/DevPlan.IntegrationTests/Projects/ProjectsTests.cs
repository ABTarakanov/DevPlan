using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Projects;

/// <summary>Проекты, стадии, распознавание веток, коммиты и очередь unmapped.</summary>
public sealed class ProjectsTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string RepoUrl = "https://git.example.test/accounting.git";
    private const string ProjectKey = "accounting";

    [Fact]
    public async Task Project_stage_status_and_permissions()
    {
        var admin = await AdminBrowserAsync();
        var developer = await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        using var developerBrowser = Factory.CreateBrowser();
        await developerBrowser.SignInWithTwoFactorAsync(Factory, "developer");

        using var created = await admin.PostApiAsync("/api/v1/projects", new
        {
            Key = ProjectKey,
            Name = "Бухгалтерия",
            Description = "Учёт",
            MemberIds = new[] { developer.User.Id },
            Repositories = new[] { new { Url = RepoUrl } },
        });
        AssertStatus(HttpStatusCode.Created, created);
        var project = await created.JsonAsync();
        var projectId = project.GetProperty("Id").GetGuid();
        Assert.Equal(ProjectKey, project.GetProperty("Key").GetString());
        Assert.Equal(1, project.GetProperty("Repositories").GetArrayLength());
        Assert.Equal(1, project.GetProperty("Members").GetArrayLength());

        using var list = await admin.GetApiAsync("/api/v1/projects");
        AssertStatus(HttpStatusCode.OK, list);
        Assert.Single((await list.JsonAsync()).EnumerateArray());

        using var stage = await admin.PostApiAsync($"/api/v1/projects/{projectId}/stages", new
        {
            Key = "02c",
            Title = "Печатные формы",
            Branch = "stage/02c-pechatnye-formy",
            PlannedStart = "2026-12-01",
            PlannedEnd = "2026-12-10",
        });
        AssertStatus(HttpStatusCode.Created, stage);
        var stageId = (await stage.JsonAsync()).GetProperty("Id").GetGuid();

        using var status = await admin.PostApiAsync($"/api/v1/stages/{stageId}/status", new
        {
            Status = "InProgress",
            Reason = "Начали работу",
        });
        AssertStatus(HttpStatusCode.OK, status);
        var changed = await status.JsonAsync();
        Assert.Equal("InProgress", changed.GetProperty("Status").GetString());
        Assert.NotEqual(JsonValueKind.Null, changed.GetProperty("ActualStart").ValueKind);
        Assert.Equal(2, changed.GetProperty("History").GetArrayLength());
        Assert.Equal("Начали работу", changed.GetProperty("History")[1].GetProperty("Reason").GetString());

        using var developerRead = await developerBrowser.GetApiAsync($"/api/v1/stages/{stageId}");
        AssertStatus(HttpStatusCode.OK, developerRead);
        using var developerWrite = await developerBrowser.PostApiAsync($"/api/v1/stages/{stageId}/status", new
        {
            Status = "Closed",
            Reason = "Закрываю",
        });
        AssertStatus(HttpStatusCode.Forbidden, developerWrite);

        using var archive = await admin.PostApiAsync($"/api/v1/projects/{projectId}/archive", new
        {
            Reason = "Проект передан",
        });
        AssertStatus(HttpStatusCode.NoContent, archive);
        using var activeList = await admin.GetApiAsync("/api/v1/projects");
        Assert.Empty((await activeList.JsonAsync()).EnumerateArray());
        using var allList = await admin.GetApiAsync("/api/v1/projects?includeArchived=true");
        var archived = Assert.Single((await allList.JsonAsync()).EnumerateArray());
        Assert.Equal("Archived", archived.GetProperty("Status").GetString());
    }

    [Fact]
    public async Task Two_sessions_with_same_new_branch_in_one_batch_create_one_stage()
    {
        var admin = await AdminBrowserAsync();
        await CreateProjectAsync(admin);
        var (agent, token) = await EnrolledAgentAsync(admin);
        var batch = new
        {
            schema_version = "1.0",
            batch_id = "duplicate-branch-batch",
            agent_id = Guid.Empty,
            sent_at = "2026-12-01T10:10:01Z",
            events = new[]
            {
                Snapshot(1, "session-a", "stage/09-odna-vetka", "2026-12-01T10:10:00Z"),
                Snapshot(1, "session-b", "stage/09-odna-vetka", "2026-12-01T10:11:00Z"),
            },
        };

        using var response = await PostBatchAsync(agent, token, batch);
        AssertStatus(HttpStatusCode.Accepted, response);

        var counts = await Factory.WithDatabaseAsync(async db => (
            Stages: await db.Stages.CountAsync(),
            Mappings: await db.StageBranchMappings.CountAsync(),
            Sessions: await db.WorkSessions.CountAsync()));
        Assert.Equal(1, counts.Stages);
        Assert.Equal(1, counts.Mappings);
        Assert.Equal(2, counts.Sessions);
    }

    [Fact]
    public async Task Snapshot_and_commit_are_mapped_to_project_and_stage()
    {
        var admin = await AdminBrowserAsync();
        var projectId = await CreateProjectAsync(admin);
        var (agent, token) = await EnrolledAgentAsync(admin);

        using var first = await PostBatchAsync(agent, token, Batch("project-batch-1", Snapshot(
            revision: 1,
            sessionId: "session-project",
            branch: "stage/02c-pechatnye-formy",
            endedAt: "2026-12-01T10:10:00Z")));
        AssertStatus(HttpStatusCode.Accepted, first);

        var mapped = await Factory.WithDatabaseAsync(async db =>
        {
            var session = await db.WorkSessions.Include(s => s.Turns).SingleAsync();
            var stage = await db.Stages.SingleAsync();
            var turn = session.Turns.Single();
            return (
                SessionProjectId: session.ProjectId,
                TurnProjectId: turn.ProjectId,
                TurnStageId: turn.StageId,
                StageKey: stage.Key,
                StageStatus: stage.Status,
                StageProjectId: stage.ProjectId);
        });
        Assert.Equal(projectId, mapped.SessionProjectId);
        Assert.Equal(projectId, mapped.TurnProjectId);
        Assert.NotNull(mapped.TurnStageId);
        Assert.Equal("02c", mapped.StageKey);
        Assert.Equal(StageStatus.InProgress, mapped.StageStatus);
        Assert.Equal(projectId, mapped.StageProjectId);

        using var commit = await PostBatchAsync(agent, token, Batch("project-batch-commit", new
        {
            type = "commit.created",
            event_id = Guid.NewGuid().ToString(),
            occurred_at = "2026-12-01T10:11:00Z",
            payload = new
            {
                sha = "56df80e9a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6",
                short_sha = "56df80e",
                project_key = ProjectKey,
                repository_url = RepoUrl,
                branch = "stage/02c-pechatnye-formy",
                committed_at = "2026-12-01T10:10:30Z",
                author_email = "dev@example.test",
                subject = "02c: формы",
                files_changed = 2,
                insertions = 20,
                deletions = 1,
            },
        }));
        AssertStatus(HttpStatusCode.Accepted, commit);
        var commitStage = await Factory.WithDatabaseAsync(async db =>
        {
            var row = await db.Commits.SingleAsync();
            return (row.ProjectId, row.StageId);
        });
        Assert.Equal(projectId, commitStage.ProjectId);
        Assert.NotNull(commitStage.StageId);

        var stageId = mapped.TurnStageId!.Value;
        using var detail = await admin.GetApiAsync($"/api/v1/stages/{stageId}");
        AssertStatus(HttpStatusCode.OK, detail);
        var card = await detail.JsonAsync();
        Assert.Equal("Стадия 02c", card.GetProperty("Title").GetString());
        Assert.Equal(1, card.GetProperty("Facts").GetProperty("Turns").GetInt32());
        Assert.Equal(1, card.GetProperty("Facts").GetProperty("Commits").GetInt32());
        Assert.Equal(160, card.GetProperty("Facts").GetProperty("TokensTotal").GetInt64());
        Assert.Equal(1, card.GetProperty("History").GetArrayLength());
        Assert.Equal("Создана автоматически по ветке stage/02c-pechatnye-formy",
            card.GetProperty("History")[0].GetProperty("Reason").GetString());

        using var config = await agent.GetAsync("/ingest/v1/config", Ct);
        AssertStatus(HttpStatusCode.OK, config);
        var projects = (await config.JsonAsync()).GetProperty("projects");
        Assert.Equal(1, projects.GetArrayLength());
        Assert.Equal(ProjectKey, projects[0].GetProperty("project_key").GetString());
        Assert.Equal(ProjectRepository.DefaultStagePattern,
            projects[0].GetProperty("stage_pattern").GetString());
    }

    [Fact]
    public async Task Adding_repository_reapplies_historical_sessions_and_commits()
    {
        var admin = await AdminBrowserAsync();
        var (agent, token) = await EnrolledAgentAsync(admin);
        using var early = await PostBatchAsync(agent, token, Batch("early-batch", Snapshot(
            revision: 1,
            sessionId: "session-early",
            branch: "stage/01-harness",
            endedAt: "2026-12-01T10:10:00Z")));
        AssertStatus(HttpStatusCode.Accepted, early);
        var before = await Factory.WithDatabaseAsync(async db =>
        {
            var session = await db.WorkSessions.Include(s => s.Turns).SingleAsync();
            return (session.ProjectId, session.Turns.Single().StageId);
        });
        Assert.Null(before.ProjectId);
        Assert.Null(before.StageId);

        var projectId = await CreateProjectAsync(admin);
        var after = await Factory.WithDatabaseAsync(async db =>
        {
            var session = await db.WorkSessions.Include(s => s.Turns).SingleAsync();
            var stage = await db.Stages.SingleAsync();
            return (
                SessionProjectId: session.ProjectId,
                TurnStageId: session.Turns.Single().StageId,
                StageKey: stage.Key,
                StageProjectId: stage.ProjectId);
        });
        Assert.Equal(projectId, after.SessionProjectId);
        Assert.NotNull(after.TurnStageId);
        Assert.Equal("01", after.StageKey);
        Assert.Equal(projectId, after.StageProjectId);
    }

    [Fact]
    public async Task Unmapped_branch_can_be_ignored_or_linked()
    {
        var admin = await AdminBrowserAsync();
        var projectId = await CreateProjectAsync(admin);
        var (agent, token) = await EnrolledAgentAsync(admin);

        using var unmappedSnapshot = await PostBatchAsync(agent, token, Batch("unmapped-1", Snapshot(
            revision: 1,
            sessionId: "session-unmapped",
            branch: "feature/no-stage",
            endedAt: "2026-12-01T10:10:00Z")));
        AssertStatus(HttpStatusCode.Accepted, unmappedSnapshot);

        using var queue = await admin.GetApiAsync("/api/v1/unmapped");
        AssertStatus(HttpStatusCode.OK, queue);
        var item = Assert.Single((await queue.JsonAsync()).EnumerateArray());
        Assert.Equal("feature/no-stage", item.GetProperty("Branch").GetString());
        Assert.Equal(projectId, item.GetProperty("ProjectId").GetGuid());
        Assert.Equal(1, item.GetProperty("Turns").GetInt32());

        using var ignored = await admin.PostApiAsync("/api/v1/unmapped/ignore", new
        {
            RepositoryUrl = RepoUrl,
            Branch = "feature/no-stage",
        });
        AssertStatus(HttpStatusCode.NoContent, ignored);
        using var empty = await admin.GetApiAsync("/api/v1/unmapped");
        Assert.Empty((await empty.JsonAsync()).EnumerateArray());

        // Игнорирование запомнилось: новая ревизия с той же веткой в очередь не возвращается.
        using var again = await PostBatchAsync(agent, token, Batch("unmapped-2", Snapshot(
            revision: 2,
            sessionId: "session-unmapped",
            branch: "feature/no-stage",
            endedAt: "2026-12-01T10:20:00Z")));
        AssertStatus(HttpStatusCode.Accepted, again);
        using var stillEmpty = await admin.GetApiAsync("/api/v1/unmapped");
        Assert.Empty((await stillEmpty.JsonAsync()).EnumerateArray());

        using var stage = await admin.PostApiAsync($"/api/v1/projects/{projectId}/stages", new
        {
            Key = "03",
            Title = "Новая стадия",
            Branch = "feature/known",
        });
        AssertStatus(HttpStatusCode.Created, stage);
        var stageId = (await stage.JsonAsync()).GetProperty("Id").GetGuid();

        using var known = await PostBatchAsync(agent, token, Batch("unmapped-3", Snapshot(
            revision: 1,
            sessionId: "session-known",
            branch: "feature/known",
            endedAt: "2026-12-01T10:30:00Z")));
        AssertStatus(HttpStatusCode.Accepted, known);
        using var knownQueue = await admin.GetApiAsync("/api/v1/unmapped");
        var knownItem = Assert.Single((await knownQueue.JsonAsync()).EnumerateArray());
        Assert.Equal("feature/known", knownItem.GetProperty("Branch").GetString());

        using var linked = await admin.PostApiAsync("/api/v1/unmapped/link", new
        {
            RepositoryUrl = RepoUrl,
            Branch = "feature/known",
            StageId = stageId,
        });
        AssertStatus(HttpStatusCode.NoContent, linked);
        using var resolved = await admin.GetApiAsync("/api/v1/unmapped");
        Assert.Empty((await resolved.JsonAsync()).EnumerateArray());
        var linkedTurns = await Factory.WithDatabaseAsync(db =>
            db.WorkTurns.CountAsync(t => t.StageId == stageId));
        Assert.Equal(1, linkedTurns);
    }

    private async Task<HttpClient> AdminBrowserAsync()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        return admin;
    }

    private static async Task<Guid> CreateProjectAsync(HttpClient admin)
    {
        using var created = await admin.PostApiAsync("/api/v1/projects", new
        {
            Key = ProjectKey,
            Name = "Бухгалтерия",
            Repositories = new[] { new { Url = RepoUrl } },
        });
        AssertStatus(HttpStatusCode.Created, created);
        return (await created.JsonAsync()).GetProperty("Id").GetGuid();
    }

    private async Task<(HttpClient Agent, string Token)> EnrolledAgentAsync(HttpClient admin)
    {
        using var code = await admin.PostApiAsync("/api/v1/agents/enrollment-codes", new { });
        AssertStatus(HttpStatusCode.OK, code);
        var agent = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
        });
        using var enroll = await agent.PostAsJsonAsync("/ingest/v1/enroll", new
        {
            enrollment_token = (await code.JsonAsync()).GetProperty("code").GetString(),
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
        events = new[] { snapshot },
    };

    private static object Snapshot(int revision, string sessionId, string branch, string endedAt) => new
    {
        type = "session.snapshot",
        event_id = Guid.NewGuid().ToString(),
        occurred_at = endedAt,
        payload = new
        {
            session_id = sessionId,
            external_session_id = sessionId,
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
                new
                {
                    model = "model-a",
                    turns = 1,
                    tokens = new { input = 10, output = 100, cache_creation = 20, cache_read = 30 },
                },
            },
            branch_tokens = new[]
            {
                new
                {
                    branch,
                    tokens = new { input = 10, output = 100, cache_creation = 20, cache_read = 30 },
                    subagent_tokens = new { input = 0, output = 0, cache_creation = 0, cache_read = 0 },
                },
            },
            turns = new[]
            {
                new
                {
                    turn_id = Guid.NewGuid().ToString(),
                    seq = 1,
                    started_at = "2026-12-01T10:00:00Z",
                    ended_at = endedAt,
                    branch,
                    stage_key = (string?)null,
                    model = "model-a",
                    is_subagent = false,
                    active_seconds = 60.0,
                    wait_seconds = 0.0,
                    break_seconds = 0.0,
                    tokens = new { input = 10, output = 100, cache_creation = 20, cache_read = 30 },
                    tool_calls = 1,
                    tool_names = (string[]?)null,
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
