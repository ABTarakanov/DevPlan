using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Projects;

/// <summary>Версии плана, baseline, утверждение, шаги, копирование, права и ограничения БД.</summary>
public sealed class StagePlansTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Plan_versions_activation_baseline_and_step_progress()
    {
        var admin = await AdminBrowserAsync();
        var stageId = await CreateStageAsync(admin);
        using var emptyActive = await admin.GetApiAsync($"/api/v1/stages/{stageId}/plan");
        AssertStatus(HttpStatusCode.OK, emptyActive);
        Assert.Equal(JsonValueKind.Null, (await emptyActive.JsonAsync()).ValueKind);

        using var created = await PostPlanAsync(admin, stageId, PlanBody());
        AssertStatus(HttpStatusCode.Created, created);
        var v1 = await created.JsonAsync();
        var v1Id = v1.GetProperty("Id").GetGuid();
        Assert.Equal(1, v1.GetProperty("Version").GetInt32());
        Assert.Equal("Draft", v1.GetProperty("Status").GetString());
        Assert.False(v1.GetProperty("IsBaseline").GetBoolean());
        Assert.Equal(0m, Decimal(v1.GetProperty("ProgressPercent")));
        Assert.Equal("12.50", v1.GetProperty("PlannedActiveHours").GetString());
        Assert.Equal(2, v1.GetProperty("Steps").GetArrayLength());
        var firstStepId = v1.GetProperty("Steps")[0].GetProperty("Id").GetGuid();
        Assert.Null(await Factory.WithDatabaseAsync(async db =>
            (await db.Stages.SingleAsync(s => s.Id == stageId)).CurrentPlanId));

        using var activated = await admin.PostApiAsync($"/api/v1/plans/{v1Id}/activate", new { });
        AssertStatus(HttpStatusCode.OK, activated);
        var activeV1 = await activated.JsonAsync();
        Assert.Equal("Active", activeV1.GetProperty("Status").GetString());
        Assert.True(activeV1.GetProperty("IsBaseline").GetBoolean());
        Assert.NotNull(activeV1.GetProperty("ApprovedAt").GetString());
        Assert.Equal(v1Id, await Factory.WithDatabaseAsync(async db =>
            (await db.Stages.SingleAsync(s => s.Id == stageId)).CurrentPlanId));

        using var done = await PatchStepAsync(admin, firstStepId, "Done");
        AssertStatus(HttpStatusCode.OK, done);
        var progressed = await done.JsonAsync();
        Assert.Equal(50m, Decimal(progressed.GetProperty("ProgressPercent")));
        Assert.Equal(1, progressed.GetProperty("CompletedSteps").GetInt32());
        Assert.NotNull(progressed.GetProperty("Steps")[0].GetProperty("CompletedAt").GetString());
        Assert.NotNull(progressed.GetProperty("Steps")[0].GetProperty("CompletedByName").GetString());

        using var copied = await PostPlanAsync(admin, stageId, new { SourcePlanId = v1Id });
        AssertStatus(HttpStatusCode.Created, copied);
        var v2 = await copied.JsonAsync();
        var v2Id = v2.GetProperty("Id").GetGuid();
        Assert.Equal(2, v2.GetProperty("Version").GetInt32());
        Assert.Equal("Draft", v2.GetProperty("Status").GetString());
        Assert.Equal(v1Id, v2.GetProperty("SourcePlanId").GetGuid());
        Assert.Equal("Planned", v2.GetProperty("Steps")[0].GetProperty("Status").GetString());
        Assert.NotEqual(firstStepId, v2.GetProperty("Steps")[0].GetProperty("Id").GetGuid());
        Assert.Equal(JsonValueKind.Null, v2.GetProperty("Steps")[0].GetProperty("CompletedAt").ValueKind);

        using var noReason = await admin.PostApiAsync($"/api/v1/plans/{v2Id}/activate", new { });
        AssertStatus(HttpStatusCode.BadRequest, noReason);
        using var replaced = await admin.PostApiAsync($"/api/v1/plans/{v2Id}/activate", new
        {
            Reason = "Уточнили оценки после ревью",
        });
        AssertStatus(HttpStatusCode.OK, replaced);
        var activeV2 = await replaced.JsonAsync();
        Assert.Equal("Active", activeV2.GetProperty("Status").GetString());
        Assert.False(activeV2.GetProperty("IsBaseline").GetBoolean());
        Assert.Equal("Уточнили оценки после ревью", activeV2.GetProperty("ChangeReason").GetString());

        using var history = await admin.GetApiAsync($"/api/v1/stages/{stageId}/plans");
        AssertStatus(HttpStatusCode.OK, history);
        var versions = (await history.JsonAsync()).EnumerateArray().ToArray();
        Assert.Equal(new[] { 2, 1 }, versions.Select(item => item.GetProperty("Version").GetInt32()));
        Assert.Equal("Archived", versions[1].GetProperty("Status").GetString());
        Assert.True(versions[1].GetProperty("IsBaseline").GetBoolean());
        Assert.Equal("Уточнили оценки после ревью", versions[1].GetProperty("ArchiveReason").GetString());

        using var archivedStep = await PatchStepAsync(admin, firstStepId, "Planned");
        AssertStatus(HttpStatusCode.Conflict, archivedStep);

        using var stage = await admin.GetApiAsync($"/api/v1/stages/{stageId}");
        AssertStatus(HttpStatusCode.OK, stage);
        var card = await stage.JsonAsync();
        Assert.Equal(v2Id, card.GetProperty("ActivePlan").GetProperty("Id").GetGuid());
        Assert.True(card.GetProperty("CanUpdateSteps").GetBoolean());

        var projectId = card.GetProperty("ProjectId").GetGuid();
        using var project = await admin.GetApiAsync($"/api/v1/projects/{projectId}");
        AssertStatus(HttpStatusCode.OK, project);
        var progress = (await project.JsonAsync()).GetProperty("PlanProgress");
        Assert.Equal(1, progress.GetProperty("StagesWithActivePlan").GetInt32());
        Assert.Equal(2, progress.GetProperty("TotalSteps").GetInt32());
        Assert.Equal(0, progress.GetProperty("CompletedSteps").GetInt32());
        Assert.Equal(0m, Decimal(progress.GetProperty("ProgressPercent")));
    }

    [Fact]
    public async Task Draft_can_be_edited_but_active_plan_is_immutable()
    {
        var admin = await AdminBrowserAsync();
        var stageId = await CreateStageAsync(admin);
        using var created = await PostPlanAsync(admin, stageId, PlanBody());
        AssertStatus(HttpStatusCode.Created, created);
        var draft = await created.JsonAsync();
        var planId = draft.GetProperty("Id").GetGuid();
        var version = draft.GetProperty("Version").GetInt32();

        using var updated = await PutPlanAsync(admin, planId, new
        {
            DueDate = "2026-12-25",
            PlannedTokens = 500_000,
            PlannedTokensBasis = "Io",
            PlannedActiveHours = "4.25",
            PlannedPeopleHours = "8.00",
            PlannedCalendarDays = 5,
            Note = "Уточнили оценки",
            Steps = new[]
            {
                new { Title = "Единственный шаг", EstimateTokens = 10_000L, EstimateHours = "1.00", AssigneeId = (Guid?)null },
            },
        });
        AssertStatus(HttpStatusCode.OK, updated);
        var edited = await updated.JsonAsync();
        Assert.Equal(version, edited.GetProperty("Version").GetInt32());
        Assert.Equal("Draft", edited.GetProperty("Status").GetString());
        Assert.Equal(500_000, edited.GetProperty("PlannedTokens").GetInt64());
        Assert.Equal("Io", edited.GetProperty("PlannedTokensBasis").GetString());
        Assert.Equal("4.25", edited.GetProperty("PlannedActiveHours").GetString());
        Assert.Equal("Уточнили оценки", edited.GetProperty("Note").GetString());
        Assert.Equal(1, edited.GetProperty("Steps").GetArrayLength());
        Assert.Equal(
            "Единственный шаг",
            edited.GetProperty("Steps")[0].GetProperty("Title").GetString());

        using var activated = await admin.PostApiAsync($"/api/v1/plans/{planId}/activate", new { });
        AssertStatus(HttpStatusCode.OK, activated);

        using var immutable = await PutPlanAsync(admin, planId, new { PlannedTokens = 1 });
        AssertStatus(HttpStatusCode.Conflict, immutable);
    }

    [Fact]
    public async Task Plan_validation_copy_scope_and_idempotency()
    {
        var admin = await AdminBrowserAsync();
        var stageId = await CreateStageAsync(admin);
        var otherStageId = await CreateStageAsync(admin, projectKey: "other", stageKey: "01");

        using var negative = await PostPlanAsync(admin, stageId, new { PlannedTokens = -1 });
        AssertStatus(HttpStatusCode.BadRequest, negative);
        using var badAssignee = await PostPlanAsync(admin, stageId, new
        {
            Steps = new[] { new { Title = "Шаг", AssigneeId = Guid.NewGuid() } },
        });
        AssertStatus(HttpStatusCode.BadRequest, badAssignee);
        using var badDays = await PostPlanAsync(admin, stageId, new { PlannedCalendarDays = 0 });
        AssertStatus(HttpStatusCode.BadRequest, badDays);

        using var first = await PostPlanAsync(admin, stageId, PlanBody(), "plan-create-1");
        AssertStatus(HttpStatusCode.Created, first);
        var firstId = (await first.JsonAsync()).GetProperty("Id").GetGuid();
        using var repeated = await PostPlanAsync(admin, stageId, PlanBody(), "plan-create-1");
        AssertStatus(HttpStatusCode.Created, repeated);
        Assert.Equal(firstId, (await repeated.JsonAsync()).GetProperty("Id").GetGuid());
        Assert.Equal(1, await Factory.WithDatabaseAsync(db => db.StagePlans.CountAsync(p => p.StageId == stageId)));

        using var crossProject = await PostPlanAsync(admin, stageId, new { SourcePlanId = firstId });
        AssertStatus(HttpStatusCode.Created, crossProject);
        var copiedId = (await crossProject.JsonAsync()).GetProperty("Id").GetGuid();
        using var moveCopy = await PostPlanAsync(admin, otherStageId, new { SourcePlanId = copiedId });
        AssertStatus(HttpStatusCode.BadRequest, moveCopy);
    }

    [Fact]
    public async Task Plan_permissions_allow_project_member_but_not_viewer_or_outsider()
    {
        var admin = await AdminBrowserAsync();
        var developer = await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        var outsider = await Factory.CreateUserWithTwoFactorAsync("outsider", AccessRoles.Developer);
        var viewer = await Factory.CreateUserWithTwoFactorAsync("viewer", AccessRoles.Viewer);
        using var developerBrowser = Factory.CreateBrowser();
        using var outsiderBrowser = Factory.CreateBrowser();
        using var viewerBrowser = Factory.CreateBrowser();
        await developerBrowser.SignInWithTwoFactorAsync(Factory, "developer");
        await outsiderBrowser.SignInWithTwoFactorAsync(Factory, "outsider");
        await viewerBrowser.SignInWithTwoFactorAsync(Factory, "viewer");

        var stageId = await CreateStageAsync(admin, memberId: developer.User.Id);
        using var created = await PostPlanAsync(admin, stageId, PlanBody());
        AssertStatus(HttpStatusCode.Created, created);
        var plan = await created.JsonAsync();
        var planId = plan.GetProperty("Id").GetGuid();
        var stepId = plan.GetProperty("Steps")[0].GetProperty("Id").GetGuid();
        using var activated = await admin.PostApiAsync($"/api/v1/plans/{planId}/activate", new { });
        AssertStatus(HttpStatusCode.OK, activated);

        using var developerCreate = await developerBrowser.PostApiAsync($"/api/v1/stages/{stageId}/plans", new { });
        AssertStatus(HttpStatusCode.Forbidden, developerCreate);
        using var developerActivate = await developerBrowser.PostApiAsync($"/api/v1/plans/{planId}/activate", new { });
        AssertStatus(HttpStatusCode.Forbidden, developerActivate);
        using var developerStep = await PatchStepAsync(developerBrowser, stepId, "Done");
        AssertStatus(HttpStatusCode.OK, developerStep);
        Assert.Equal("Тест developer", (await developerStep.JsonAsync())
            .GetProperty("Steps")[0].GetProperty("CompletedByName").GetString());

        using var outsiderStep = await PatchStepAsync(outsiderBrowser, stepId, "InProgress");
        AssertStatus(HttpStatusCode.Forbidden, outsiderStep);
        using var viewerStep = await PatchStepAsync(viewerBrowser, stepId, "Planned");
        AssertStatus(HttpStatusCode.Forbidden, viewerStep);
        using var viewerRead = await viewerBrowser.GetApiAsync($"/api/v1/stages/{stageId}/plan");
        AssertStatus(HttpStatusCode.OK, viewerRead);
    }

    [Fact]
    public async Task Active_plan_and_version_constraints_are_enforced_by_database()
    {
        var admin = await AdminBrowserAsync();
        var stageId = await CreateStageAsync(admin);
        using var created = await PostPlanAsync(admin, stageId, PlanBody());
        AssertStatus(HttpStatusCode.Created, created);
        var planId = (await created.JsonAsync()).GetProperty("Id").GetGuid();
        using var activated = await admin.PostApiAsync($"/api/v1/plans/{planId}/activate", new { });
        AssertStatus(HttpStatusCode.OK, activated);

        await Factory.WithDatabaseAsync(async db =>
        {
            db.StagePlans.Add(new StagePlan
            {
                Id = Guid.CreateVersion7(Factory.Clock.GetUtcNow()),
                StageId = stageId,
                Version = 2,
                Status = StagePlanStatus.Active,
                PlannedTokensBasis = PlannedTokensBasis.Total,
                CreatedAt = Factory.Clock.GetUtcNow(),
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
            return true;
        });
    }

    private async Task<HttpClient> AdminBrowserAsync()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        return admin;
    }

    private async Task<Guid> CreateStageAsync(
        HttpClient admin,
        string projectKey = "accounting",
        string stageKey = "03",
        Guid? memberId = null)
    {
        using var project = await admin.PostApiAsync("/api/v1/projects", new
        {
            Key = projectKey,
            Name = $"Проект {projectKey}",
            MemberIds = memberId is null ? null : new[] { memberId.Value },
        });
        AssertStatus(HttpStatusCode.Created, project);
        var projectId = (await project.JsonAsync()).GetProperty("Id").GetGuid();
        using var stage = await admin.PostApiAsync($"/api/v1/projects/{projectId}/stages", new
        {
            Key = stageKey,
            Title = $"Стадия {stageKey}",
        });
        AssertStatus(HttpStatusCode.Created, stage);
        return (await stage.JsonAsync()).GetProperty("Id").GetGuid();
    }

    private static object PlanBody() => new
    {
        DueDate = "2026-12-20",
        PlannedTokens = 1_000_000,
        PlannedTokensBasis = "Total",
        PlannedActiveHours = "12.50",
        PlannedPeopleHours = "24.00",
        PlannedCalendarDays = 15,
        Note = "План стадии",
        Steps = new[]
        {
            new { Title = "Модель и миграция", EstimateTokens = 100_000L, EstimateHours = "3.50", AssigneeId = (Guid?)null },
            new { Title = "API и интерфейс", EstimateTokens = 200_000L, EstimateHours = "5.00", AssigneeId = (Guid?)null },
        },
    };

    private static decimal Decimal(JsonElement element) =>
        decimal.Parse(element.GetString()!, System.Globalization.CultureInfo.InvariantCulture);

    private static Task<HttpResponseMessage> PostPlanAsync(
        HttpClient client, Guid stageId, object body, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/stages/{stageId}/plans")
        {
            Content = JsonContent.Create(body),
        };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(request, Ct);
    }

    private static Task<HttpResponseMessage> PutPlanAsync(
        HttpClient client, Guid planId, object body) =>
        client.PutAsJsonAsync($"/api/v1/plans/{planId}", body, Ct);

    private static Task<HttpResponseMessage> PatchStepAsync(HttpClient client, Guid stepId, string status) =>
        client.PatchAsJsonAsync($"/api/v1/steps/{stepId}", new { Status = status }, Ct);
}
