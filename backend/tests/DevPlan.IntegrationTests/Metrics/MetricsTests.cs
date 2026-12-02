using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DevPlan.Api.Metrics;
using DevPlan.Api.Workload;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Metrics;

/// <summary>План / факт, ETA и health, снимки прогноза, алерты, настройки порогов и сводка обзора.</summary>
public sealed class MetricsTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Plan_fact_and_forecast_use_baseline_plan_activity_and_step_velocity()
    {
        var (admin, adminUser) = await AdminAsync();
        var (projectId, stageId) = await CreateProjectAndStageAsync(admin);
        var today = LocalToday();
        var dueDate = today.AddDays(30);
        var (_, steps) = await CreateActivePlanAsync(admin, stageId, dueDate);
        using var done = await PatchStepAsync(admin, steps[0], "Done");
        AssertStatus(HttpStatusCode.OK, done);

        await AddTurnsAsync(
            projectId, stageId, adminUser.Id,
            [today.AddDays(-3), today.AddDays(-2), today.AddDays(-1), today],
            tokensPerTurn: 100_000,
            activeSecondsPerTurn: 1800);

        using var manual = await PostManualAsync(admin, new
        {
            WorkDate = today.ToString("yyyy-MM-dd"),
            ProjectId = projectId,
            StageId = stageId,
            Minutes = 600,
            Category = "Review",
        });
        AssertStatus(HttpStatusCode.Created, manual);

        using var planFact = await admin.GetApiAsync($"/api/v1/plan-fact?projectId={projectId}");
        AssertStatus(HttpStatusCode.OK, planFact);
        var body = await planFact.JsonAsync();
        var row = body.GetProperty("Rows").EnumerateArray().Single();
        var plan = row.GetProperty("Plan");
        var actual = row.GetProperty("Actual");
        var variance = row.GetProperty("Variance");
        var forecast = row.GetProperty("Forecast");

        Assert.True(plan.GetProperty("HasPlan").GetBoolean());
        Assert.True(plan.GetProperty("IsBaseline").GetBoolean());
        Assert.Equal(1, plan.GetProperty("Version").GetInt32());
        Assert.Equal(2, plan.GetProperty("TotalSteps").GetInt32());
        Assert.Equal(1, plan.GetProperty("CompletedSteps").GetInt32());
        Assert.Equal(50m, Decimal(plan.GetProperty("ProgressPercent")));
        Assert.Equal(1_000_000L, plan.GetProperty("PlannedTokens").GetInt64());

        Assert.Equal(400_000L, actual.GetProperty("TokensTotal").GetInt64());
        Assert.Equal(2m, Decimal(actual.GetProperty("ActiveHours")));
        Assert.Equal(600, actual.GetProperty("ManualMinutes").GetInt32());
        Assert.Equal(10m, Decimal(actual.GetProperty("PeopleHours")));
        Assert.Equal(1, actual.GetProperty("Sessions").GetInt32());
        Assert.Equal(4, actual.GetProperty("Turns").GetInt32());

        Assert.Equal(-600_000L, variance.GetProperty("Tokens").GetInt64());
        Assert.Equal(40m, Decimal(variance.GetProperty("TokensPercent")));
        Assert.Equal(16m, Decimal(variance.GetProperty("ActivePercent")));
        Assert.Equal("OnTrack", variance.GetProperty("Deviation").GetString());

        Assert.Equal("Steps", forecast.GetProperty("Method").GetString());
        Assert.Equal("Low", forecast.GetProperty("Confidence").GetString());
        Assert.Equal("OnTrack", forecast.GetProperty("Health").GetString());
        Assert.Equal(1, forecast.GetProperty("RemainingSteps").GetInt32());
        Assert.Equal(today.AddDays(14).ToString("yyyy-MM-dd"), forecast.GetProperty("EtaDate").GetString());
        Assert.Equal(4, forecast.GetProperty("ActiveDays14").GetInt32());

        using var forecastResponse = await admin.GetApiAsync(
            $"/api/v1/forecast?stageId={stageId}&includeClosed=true");
        AssertStatus(HttpStatusCode.OK, forecastResponse);
        var forecastBody = await forecastResponse.JsonAsync();
        Assert.Equal(
            "OnTrack",
            forecastBody.GetProperty("Stages")[0].GetProperty("Forecast").GetProperty("Health").GetString());
        Assert.Equal(0, forecastBody.GetProperty("History").GetArrayLength());

        using var stage = await admin.GetApiAsync($"/api/v1/stages/{stageId}");
        AssertStatus(HttpStatusCode.OK, stage);
        var stageBody = await stage.JsonAsync();
        Assert.Equal(50m, Decimal(stageBody.GetProperty("PlanFact")
            .GetProperty("Plan").GetProperty("ProgressPercent")));
        Assert.Equal(0, stageBody.GetProperty("ForecastHistory").GetArrayLength());

        await using var scope = Factory.Services.CreateAsyncScope();
        var snapshots = scope.ServiceProvider.GetRequiredService<ForecastSnapshotService>();
        Assert.Equal(1, await snapshots.CaptureTodayAsync(Ct));
        Assert.Equal(1, await snapshots.CaptureTodayAsync(Ct));
        Assert.Equal(1, await snapshots.CaptureAsync(today.AddDays(-1), Ct));

        using var history = await admin.GetApiAsync(
            $"/api/v1/forecast?stageId={stageId}&includeClosed=true");
        AssertStatus(HttpStatusCode.OK, history);
        var historyBody = await history.JsonAsync();
        Assert.Equal(2, historyBody.GetProperty("History").GetArrayLength());
        Assert.Equal(today.ToString("yyyy-MM-dd"),
            historyBody.GetProperty("History")[0].GetProperty("SnapshotDate").GetString());
    }

    [Fact]
    public async Task Alerts_are_synchronized_acknowledged_resolved_and_reopened()
    {
        var (admin, adminUser) = await AdminAsync();
        var (projectId, stageId) = await CreateProjectAndStageAsync(admin);
        using var status = await admin.PostApiAsync(
            $"/api/v1/stages/{stageId}/status",
            new { Status = "InProgress", Reason = "Взяли в работу" });
        AssertStatus(HttpStatusCode.OK, status);
        await Factory.WithDatabaseAsync(async db =>
        {
            var stage = await db.Stages.SingleAsync(item => item.Id == stageId);
            stage.CreatedAt = Factory.Clock.GetUtcNow().AddDays(-10);
            stage.ActualStart = Factory.Clock.GetUtcNow().AddDays(-10);
            await db.SaveChangesAsync(Ct);
            return true;
        });

        using var first = await admin.GetApiAsync("/api/v1/alerts");
        AssertStatus(HttpStatusCode.OK, first);
        var firstBody = await first.JsonAsync();
        var idle = firstBody.GetProperty("Items").EnumerateArray()
            .Single(item => item.GetProperty("Type").GetString() == "Idle");
        var idleId = idle.GetProperty("Id").GetGuid();
        Assert.Equal("Warning", idle.GetProperty("Severity").GetString());
        Assert.Equal("Open", idle.GetProperty("Status").GetString());
        Assert.Equal($"/stages/{stageId}", idle.GetProperty("Link").GetString());
        Assert.Equal(1, firstBody.GetProperty("Open").GetInt32());

        using var acknowledged = await admin.PostApiAsync(
            $"/api/v1/alerts/{idleId}/acknowledge");
        AssertStatus(HttpStatusCode.OK, acknowledged);
        var acknowledgedBody = await acknowledged.JsonAsync();
        Assert.Equal("Acknowledged", acknowledgedBody.GetProperty("Status").GetString());
        Assert.Equal("Тест admin", acknowledgedBody.GetProperty("AcknowledgedByName").GetString());

        using var stillOpen = await admin.GetApiAsync("/api/v1/alerts");
        AssertStatus(HttpStatusCode.OK, stillOpen);
        Assert.Equal(1, (await stillOpen.JsonAsync()).GetProperty("Acknowledged").GetInt32());

        using var resolved = await admin.PostApiAsync($"/api/v1/alerts/{idleId}/resolve");
        AssertStatus(HttpStatusCode.OK, resolved);
        Assert.Equal("Resolved", (await resolved.JsonAsync()).GetProperty("Status").GetString());

        using var reopened = await admin.GetApiAsync("/api/v1/alerts");
        AssertStatus(HttpStatusCode.OK, reopened);
        var reopenedBody = await reopened.JsonAsync();
        var reopenedIdle = reopenedBody.GetProperty("Items").EnumerateArray()
            .Single(item => item.GetProperty("Type").GetString() == "Idle"
                            && item.GetProperty("Status").GetString() == "Open");
        Assert.NotEqual(idleId, reopenedIdle.GetProperty("Id").GetGuid());
        Assert.Equal("Open", reopenedIdle.GetProperty("Status").GetString());
        Assert.Equal(1, reopenedBody.GetProperty("Resolved").GetInt32());

        var agentId = await EnsureAgentAsync(adminUser.Id, Factory.Clock.GetUtcNow().AddHours(-48));
        using var offline = await admin.GetApiAsync("/api/v1/alerts");
        AssertStatus(HttpStatusCode.OK, offline);
        var offlineAlert = (await offline.JsonAsync()).GetProperty("Items").EnumerateArray()
            .Single(item => item.GetProperty("Type").GetString() == "AgentOffline");
        Assert.Equal("Agent", offlineAlert.GetProperty("EntityType").GetString());
        Assert.Equal("/agents", offlineAlert.GetProperty("Link").GetString());

        await SetAgentSeenAsync(agentId, Factory.Clock.GetUtcNow());
        using var onlineAgain = await admin.GetApiAsync("/api/v1/alerts");
        AssertStatus(HttpStatusCode.OK, onlineAgain);
        var onlineBody = await onlineAgain.JsonAsync();
        Assert.DoesNotContain(
            onlineBody.GetProperty("Items").EnumerateArray(),
            item => item.GetProperty("Type").GetString() == "AgentOffline"
                    && item.GetProperty("Status").GetString() == "Open");

        var (spikeProjectId, spikeStageId) = await CreateProjectAndStageAsync(
            admin, key: "spike", stageKey: "05");
        var today = LocalToday();
        for (var offset = 8; offset >= 2; offset--)
        {
            await AddTurnsAsync(
                spikeProjectId, spikeStageId, adminUser.Id, [today.AddDays(-offset)],
                tokensPerTurn: 10_000, activeSecondsPerTurn: 60);
        }

        await AddTurnsAsync(
            spikeProjectId, spikeStageId, adminUser.Id, [today.AddDays(-1)],
            tokensPerTurn: 5_000_000, activeSecondsPerTurn: 60);

        using var spike = await admin.GetApiAsync("/api/v1/alerts");
        AssertStatus(HttpStatusCode.OK, spike);
        var spikeAlert = (await spike.JsonAsync()).GetProperty("Items").EnumerateArray()
            .Single(item => item.GetProperty("Type").GetString() == "TokenSpike");
        Assert.Equal("Warning", spikeAlert.GetProperty("Severity").GetString());
        Assert.Contains("Всплеск токенов", spikeAlert.GetProperty("Message").GetString());
    }

    [Fact]
    public async Task Dashboard_collects_risks_upcoming_alerts_and_overload()
    {
        var (admin, _) = await AdminAsync();
        var today = LocalToday();
        var (projectId, overdueStageId) = await CreateProjectAndStageAsync(
            admin, key: "risky", stageKey: "01");
        await CreateActivePlanAsync(admin, overdueStageId, today.AddDays(-2), steps: false);
        var (_, upcomingStageId) = await CreateProjectAndStageAsync(
            admin, key: "upcoming", stageKey: "02");
        await CreateActivePlanAsync(admin, upcomingStageId, today.AddDays(3), steps: false);

        using var manual = await PostManualAsync(admin, new
        {
            WorkDate = today.ToString("yyyy-MM-dd"),
            ProjectId = projectId,
            Minutes = 800,
            Category = "Other",
        });
        AssertStatus(HttpStatusCode.Created, manual);

        using var alerts = await admin.GetApiAsync("/api/v1/alerts");
        AssertStatus(HttpStatusCode.OK, alerts);
        var alertsBody = await alerts.JsonAsync();
        Assert.True(
            alertsBody.GetProperty("Open").GetInt32() >= 1,
            alertsBody.GetRawText());

        using var dashboard = await admin.GetApiAsync("/api/v1/dashboard");
        AssertStatus(HttpStatusCode.OK, dashboard);
        var body = await dashboard.JsonAsync();
        Assert.True(body.GetProperty("StagesOverdue").GetInt32() >= 1);
        Assert.True(body.GetProperty("OpenAlerts").GetInt32() >= 1);
        Assert.True(body.GetProperty("OverloadedPeople").GetInt32() >= 1);
        Assert.Contains(
            body.GetProperty("RiskStages").EnumerateArray(),
            item => item.GetProperty("StageId").GetGuid() == overdueStageId);
        Assert.Contains(
            body.GetProperty("UpcomingCompletions").EnumerateArray(),
            item => item.GetProperty("StageId").GetGuid() == upcomingStageId);
        Assert.True(body.GetProperty("RecentAlerts").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task Forecast_settings_validate_defaults_and_require_admin_for_changes()
    {
        var (admin, _) = await AdminAsync();
        _ = await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        _ = await Factory.CreateUserWithTwoFactorAsync("techlead", AccessRoles.TechLead);
        using var developerBrowser = Factory.CreateBrowser();
        using var techLeadBrowser = Factory.CreateBrowser();
        await developerBrowser.SignInWithTwoFactorAsync(Factory, "developer");
        await techLeadBrowser.SignInWithTwoFactorAsync(Factory, "techlead");

        using var defaults = await admin.GetApiAsync("/api/v1/settings/forecast");
        AssertStatus(HttpStatusCode.OK, defaults);
        var defaultBody = await defaults.JsonAsync();
        Assert.Equal(110m, Decimal(defaultBody.GetProperty("PlanFactWarningPercent")));
        Assert.Equal(130m, Decimal(defaultBody.GetProperty("PlanFactCriticalPercent")));
        Assert.Equal(7, defaultBody.GetProperty("AtRiskDays").GetInt32());
        Assert.Equal(3, defaultBody.GetProperty("IdleStageDays").GetInt32());
        Assert.Equal(24, defaultBody.GetProperty("AgentOfflineHours").GetInt32());
        Assert.Equal(2.5m, Decimal(defaultBody.GetProperty("TokenSpikeMultiplier")));
        Assert.Equal(1_000_000L, defaultBody.GetProperty("TokenSpikeMinTokens").GetInt64());

        using var developerRead = await developerBrowser.GetApiAsync("/api/v1/settings/forecast");
        AssertStatus(HttpStatusCode.Forbidden, developerRead);
        using var techLeadRead = await techLeadBrowser.GetApiAsync("/api/v1/settings/forecast");
        AssertStatus(HttpStatusCode.OK, techLeadRead);

        try
        {
            using var invalid = await admin.PutAsJsonAsync(
                "/api/v1/settings/forecast",
                new
                {
                    PlanFactWarningPercent = "130",
                    PlanFactCriticalPercent = "110",
                    AtRiskDays = 7,
                    IdleStageDays = 3,
                    AgentOfflineHours = 24,
                    TokenSpikeMultiplier = "2.5",
                    TokenSpikeMinTokens = 1_000_000,
                },
                Ct);
            AssertStatus(HttpStatusCode.BadRequest, invalid);

            using var techLeadUpdate = await techLeadBrowser.PutAsJsonAsync(
                "/api/v1/settings/forecast",
                new
                {
                    PlanFactWarningPercent = "115",
                    PlanFactCriticalPercent = "140",
                    AtRiskDays = 5,
                    IdleStageDays = 4,
                    AgentOfflineHours = 12,
                    TokenSpikeMultiplier = "3",
                    TokenSpikeMinTokens = 500_000,
                },
                Ct);
            AssertStatus(HttpStatusCode.Forbidden, techLeadUpdate);

            using var updated = await admin.PutAsJsonAsync(
                "/api/v1/settings/forecast",
                new
                {
                    PlanFactWarningPercent = "115",
                    PlanFactCriticalPercent = "140",
                    AtRiskDays = 5,
                    IdleStageDays = 4,
                    AgentOfflineHours = 12,
                    TokenSpikeMultiplier = "3",
                    TokenSpikeMinTokens = 500_000,
                },
                Ct);
            AssertStatus(HttpStatusCode.OK, updated);
            var updatedBody = await updated.JsonAsync();
            Assert.Equal(115m, Decimal(updatedBody.GetProperty("PlanFactWarningPercent")));
            Assert.Equal(5, updatedBody.GetProperty("AtRiskDays").GetInt32());

            using var planFact = await admin.GetApiAsync("/api/v1/plan-fact");
            AssertStatus(HttpStatusCode.OK, planFact);
            var thresholds = (await planFact.JsonAsync()).GetProperty("Thresholds");
            Assert.Equal(115m, Decimal(thresholds.GetProperty("PlanFactWarningPercent")));
            Assert.Equal(5, thresholds.GetProperty("AtRiskDays").GetInt32());
        }
        finally
        {
            using var restore = await admin.PutAsJsonAsync(
                "/api/v1/settings/forecast",
                new
                {
                    PlanFactWarningPercent = "110",
                    PlanFactCriticalPercent = "130",
                    AtRiskDays = 7,
                    IdleStageDays = 3,
                    AgentOfflineHours = 24,
                    TokenSpikeMultiplier = "2.5",
                    TokenSpikeMinTokens = 1_000_000,
                },
                Ct);
            AssertStatus(HttpStatusCode.OK, restore);
        }
    }

    private async Task<(HttpClient Admin, AppUser User)> AdminAsync()
    {
        var (user, _) = await Factory.CreateUserWithTwoFactorAsync("admin");
        var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        return (admin, user);
    }

    private async Task<(Guid ProjectId, Guid StageId)> CreateProjectAndStageAsync(
        HttpClient admin, string key = "accounting", string stageKey = "03")
    {
        using var project = await admin.PostApiAsync("/api/v1/projects", new
        {
            Key = key,
            Name = $"Проект {key}",
        });
        AssertStatus(HttpStatusCode.Created, project);
        var projectId = (await project.JsonAsync()).GetProperty("Id").GetGuid();
        using var stage = await admin.PostApiAsync($"/api/v1/projects/{projectId}/stages", new
        {
            Key = stageKey,
            Title = $"Стадия {stageKey}",
        });
        AssertStatus(HttpStatusCode.Created, stage);
        return (projectId, (await stage.JsonAsync()).GetProperty("Id").GetGuid());
    }

    private static async Task<(Guid PlanId, Guid[] Steps)> CreateActivePlanAsync(
        HttpClient admin,
        Guid stageId,
        DateOnly dueDate,
        bool steps = true)
    {
        using var created = await PostPlanAsync(admin, stageId, new
        {
            DueDate = dueDate.ToString("yyyy-MM-dd"),
            PlannedTokens = 1_000_000L,
            PlannedTokensBasis = "Total",
            PlannedActiveHours = "12.50",
            PlannedPeopleHours = "24.00",
            PlannedCalendarDays = 15,
            Note = "План стадии",
            Steps = steps
                ? new[]
                {
                    new
                    {
                        Title = "Модель и миграция",
                        EstimateTokens = 100_000L,
                        EstimateHours = "3.50",
                        AssigneeId = (Guid?)null,
                    },
                    new
                    {
                        Title = "API и интерфейс",
                        EstimateTokens = 200_000L,
                        EstimateHours = "5.00",
                        AssigneeId = (Guid?)null,
                    },
                }
                : [],
        });
        AssertStatus(HttpStatusCode.Created, created);
        var plan = await created.JsonAsync();
        var planId = plan.GetProperty("Id").GetGuid();
        using var activated = await admin.PostApiAsync($"/api/v1/plans/{planId}/activate", new { });
        AssertStatus(HttpStatusCode.OK, activated);
        return (planId, plan.GetProperty("Steps").EnumerateArray()
            .Select(step => step.GetProperty("Id").GetGuid())
            .ToArray());
    }

    private async Task AddTurnsAsync(
        Guid projectId,
        Guid stageId,
        Guid userId,
        IReadOnlyList<DateOnly> days,
        long tokensPerTurn,
        double activeSecondsPerTurn)
    {
        var now = Factory.Clock.GetUtcNow();
        var agentId = await EnsureAgentAsync(userId, now);
        await Factory.WithDatabaseAsync(async db =>
        {
            var externalId = Guid.NewGuid().ToString("N");
            var session = new WorkSession
            {
                Id = Guid.CreateVersion7(now),
                AgentId = agentId,
                UserId = userId,
                ProjectId = projectId,
                ExternalSessionId = externalId,
                ProjectKey = "accounting",
                RepositoryUrl = "https://example.test/accounting",
                RepositoryKey = "https://example.test/accounting",
                StartedAt = WorkloadTime.StartOfDayUtc(days[0], TimeZoneInfo.Utc).AddHours(9),
                EndedAt = WorkloadTime.StartOfDayUtc(days[^1], TimeZoneInfo.Utc).AddHours(18),
                TimeZone = "Europe/Moscow",
                AgentVersion = "1.0.0",
                IsFinal = true,
                Revision = 1,
                TurnCount = days.Count,
                ActiveSeconds = activeSecondsPerTurn * days.Count,
                PayloadHash = externalId,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.WorkSessions.Add(session);
            for (var index = 0; index < days.Count; index++)
            {
                var start = WorkloadTime.StartOfDayUtc(days[index], TimeZoneInfo.Utc).AddHours(9);
                db.WorkTurns.Add(new WorkTurn
                {
                    Id = Guid.CreateVersion7(start),
                    SessionId = session.Id,
                    ProjectId = projectId,
                    StageId = stageId,
                    TurnId = $"turn-{index}",
                    Seq = index + 1,
                    StartedAt = start,
                    EndedAt = start.AddMinutes(30),
                    Model = "claude",
                    ActiveSeconds = activeSecondsPerTurn,
                    TokensInput = tokensPerTurn,
                });
            }

            await db.SaveChangesAsync(Ct);
            return true;
        });
    }

    private async Task<Guid> EnsureAgentAsync(Guid userId, DateTimeOffset lastSeenAt) =>
        await Factory.WithDatabaseAsync(async db =>
        {
            var agent = await db.Agents.SingleOrDefaultAsync(item => item.MachineId == "metrics-agent");
            if (agent is null)
            {
                agent = new Agent
                {
                    Id = Guid.CreateVersion7(lastSeenAt),
                    UserId = userId,
                    MachineId = "metrics-agent",
                    Name = "Машина метрик",
                    Os = "Windows",
                    Version = "1.0.0",
                    TimeZone = "Europe/Moscow",
                    CreatedAt = lastSeenAt,
                    LastSeenAt = lastSeenAt,
                    LastHeartbeatAt = lastSeenAt,
                    LastStatus = "active",
                    Status = AgentStatus.Active,
                };
                db.Agents.Add(agent);
            }
            else
            {
                agent.LastSeenAt = lastSeenAt;
                agent.LastHeartbeatAt = lastSeenAt;
            }

            await db.SaveChangesAsync(Ct);
            return agent.Id;
        });

    private async Task SetAgentSeenAsync(Guid agentId, DateTimeOffset lastSeenAt) =>
        await Factory.WithDatabaseAsync(async db =>
        {
            var agent = await db.Agents.SingleAsync(item => item.Id == agentId);
            agent.LastSeenAt = lastSeenAt;
            agent.LastHeartbeatAt = lastSeenAt;
            await db.SaveChangesAsync(Ct);
            return true;
        });

    private DateOnly LocalToday() =>
        WorkloadTime.Today(Factory.Clock.GetUtcNow(), WorkloadTime.Resolve("Europe/Moscow"));

    private static decimal Decimal(JsonElement element) =>
        decimal.Parse(element.GetString()!, CultureInfo.InvariantCulture);

    private static Task<HttpResponseMessage> PostPlanAsync(
        HttpClient client, Guid stageId, object body) =>
        client.PostAsJsonAsync($"/api/v1/stages/{stageId}/plans", body, Ct);

    private static Task<HttpResponseMessage> PatchStepAsync(
        HttpClient client, Guid stepId, string status) =>
        client.PatchAsJsonAsync($"/api/v1/steps/{stepId}", new { Status = status }, Ct);

    private static Task<HttpResponseMessage> PostManualAsync(
        HttpClient client, object body) =>
        client.PostAsJsonAsync("/api/v1/manual-time", body, Ct);
}
