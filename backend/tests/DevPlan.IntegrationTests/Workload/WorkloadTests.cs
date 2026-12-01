using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DevPlan.Api.Workload;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Users;
using DevPlan.Domain.Workload;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Workload;

/// <summary>Занятость: ручные отметки, отсутствия, присутствие и дневные агрегаты команды.</summary>
public sealed class WorkloadTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Manual_time_entries_are_editable_for_seven_days_and_sum_per_day()
    {
        var admin = await AdminBrowserAsync();
        var developer = await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        var other = await Factory.CreateUserWithTwoFactorAsync("other", AccessRoles.Developer);
        using var developerBrowser = Factory.CreateBrowser();
        using var otherBrowser = Factory.CreateBrowser();
        await developerBrowser.SignInWithTwoFactorAsync(Factory, "developer");
        await otherBrowser.SignInWithTwoFactorAsync(Factory, "other");
        var (projectId, stageId) = await CreateProjectAndStageAsync(admin);
        var today = LocalToday();

        using var created = await PostManualAsync(
            developerBrowser,
            new
            {
                WorkDate = today.ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                StageId = stageId,
                Minutes = 120,
                Category = "Meetings",
                Note = "Планирование",
            },
            "manual-1");
        AssertStatus(HttpStatusCode.Created, created);
        var entry = await created.JsonAsync();
        var entryId = entry.GetProperty("Id").GetGuid();
        Assert.Equal(120, entry.GetProperty("Minutes").GetInt32());
        Assert.Equal("Meetings", entry.GetProperty("Category").GetString());
        Assert.True(entry.GetProperty("CanEdit").GetBoolean());
        Assert.Equal("Планирование", entry.GetProperty("Note").GetString());

        using var repeated = await PostManualAsync(
            developerBrowser,
            new
            {
                WorkDate = today.ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                Minutes = 120,
                Category = "Meetings",
            },
            "manual-1");
        AssertStatus(HttpStatusCode.Created, repeated);
        Assert.Equal(entryId, (await repeated.JsonAsync()).GetProperty("Id").GetGuid());
        Assert.Equal(1, await Factory.WithDatabaseAsync(db => db.ManualTimeEntries.CountAsync()));

        using var tooMuch = await PostManualAsync(
            developerBrowser,
            new
            {
                WorkDate = today.ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                Minutes = 800,
                Category = "Other",
            });
        AssertStatus(HttpStatusCode.Created, tooMuch);

        using var overflow = await PostManualAsync(
            developerBrowser,
            new
            {
                WorkDate = today.ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                Minutes = 700,
                Category = "Other",
            });
        AssertStatus(HttpStatusCode.BadRequest, overflow);

        using var future = await PostManualAsync(
            developerBrowser,
            new
            {
                WorkDate = today.AddDays(1).ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                Minutes = 30,
                Category = "Other",
            });
        AssertStatus(HttpStatusCode.BadRequest, future);

        using var tooOld = await PostManualAsync(
            developerBrowser,
            new
            {
                WorkDate = today.AddDays(-8).ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                Minutes = 30,
                Category = "Other",
            });
        AssertStatus(HttpStatusCode.Forbidden, tooOld);

        using var aiSession = await PostManualAsync(
            developerBrowser,
            new
            {
                WorkDate = today.ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                Minutes = 30,
                Category = "AiSession",
            });
        AssertStatus(HttpStatusCode.BadRequest, aiSession);

        using var ownEdit = await PatchManualAsync(developerBrowser, entryId, new
        {
            Minutes = 90,
            Note = "Уточнил",
        });
        AssertStatus(HttpStatusCode.OK, ownEdit);
        Assert.Equal(90, (await ownEdit.JsonAsync()).GetProperty("Minutes").GetInt32());

        using var foreignEdit = await PatchManualAsync(otherBrowser, entryId, new { Minutes = 10 });
        AssertStatus(HttpStatusCode.Forbidden, foreignEdit);

        using var adminEdit = await PatchManualAsync(admin, entryId, new { Minutes = 60 });
        AssertStatus(HttpStatusCode.OK, adminEdit);
        Assert.Equal(60, (await adminEdit.JsonAsync()).GetProperty("Minutes").GetInt32());

        using var backfill = await PostManualAsync(
            admin,
            new
            {
                UserId = developer.User.Id,
                WorkDate = today.AddDays(-10).ToString("yyyy-MM-dd"),
                ProjectId = projectId,
                Minutes = 45,
                Category = "Review",
            });
        AssertStatus(HttpStatusCode.Created, backfill);
        var backfilledId = (await backfill.JsonAsync()).GetProperty("Id").GetGuid();

        using var developerOldEdit = await PatchManualAsync(
            developerBrowser, backfilledId, new { Minutes = 20 });
        AssertStatus(HttpStatusCode.Forbidden, developerOldEdit);
        using var adminOldEdit = await PatchManualAsync(admin, backfilledId, new { Minutes = 50 });
        AssertStatus(HttpStatusCode.OK, adminOldEdit);

        using var deleted = await developerBrowser.DeleteAsync(
            $"/api/v1/manual-time/{entryId}", Ct);
        AssertStatus(HttpStatusCode.NoContent, deleted);
        using var foreignDelete = await developerBrowser.DeleteAsync(
            $"/api/v1/manual-time/{backfilledId}", Ct);
        AssertStatus(HttpStatusCode.Forbidden, foreignDelete);

        using var card = await developerBrowser.GetApiAsync(
            $"/api/v1/developers/{developer.User.Id}/workload" +
            $"?from={today.AddDays(-10):yyyy-MM-dd}&to={today:yyyy-MM-dd}");
        AssertStatus(HttpStatusCode.OK, card);
        Assert.Equal(2, (await card.JsonAsync()).GetProperty("ManualEntries").GetArrayLength());
    }

    [Fact]
    public async Task Absence_reduces_capacity_and_other_employees_cannot_see_it()
    {
        var admin = await AdminBrowserAsync();
        var developer = await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        var other = await Factory.CreateUserWithTwoFactorAsync("other", AccessRoles.Developer);
        using var developerBrowser = Factory.CreateBrowser();
        using var otherBrowser = Factory.CreateBrowser();
        await developerBrowser.SignInWithTwoFactorAsync(Factory, "developer");
        await otherBrowser.SignInWithTwoFactorAsync(Factory, "other");
        var (projectId, _) = await CreateProjectAndStageAsync(admin);
        var today = LocalToday();
        var workday = PreviousWorkday(today);

        using var created = await PostAbsenceAsync(developerBrowser, new
        {
            FromDate = workday.ToString("yyyy-MM-dd"),
            ToDate = workday.ToString("yyyy-MM-dd"),
            Type = "Vacation",
            Note = "Отпуск на день",
        });
        AssertStatus(HttpStatusCode.Created, created);
        var absenceId = (await created.JsonAsync()).GetProperty("Id").GetGuid();

        using var withAbsence = await GetCardAsync(developerBrowser, developer.User.Id, workday, workday);
        AssertStatus(HttpStatusCode.OK, withAbsence);
        var absentCard = await withAbsence.JsonAsync();
        var absentDay = absentCard.GetProperty("Days")[0];
        Assert.Equal(0, absentDay.GetProperty("CapacityMinutes").GetInt32());
        Assert.Equal(480, absentDay.GetProperty("AbsenceMinutes").GetInt32());
        Assert.Equal(JsonValueKind.Null, absentDay.GetProperty("LoadPercent").ValueKind);
        Assert.Equal(480, absentCard.GetProperty("Totals").GetProperty("AbsenceMinutes").GetInt32());
        Assert.Equal(0, absentCard.GetProperty("Totals").GetProperty("CapacityMinutes").GetInt32());
        Assert.False(absentCard.GetProperty("Today").GetProperty("IsAbsent").GetBoolean());

        using var manual = await PostManualAsync(developerBrowser, new
        {
            WorkDate = workday.ToString("yyyy-MM-dd"),
            ProjectId = projectId,
            Minutes = 120,
            Category = "ManualDevelopment",
        });
        AssertStatus(HttpStatusCode.Created, manual);

        using var partial = await developerBrowser.PatchAsJsonAsync(
            $"/api/v1/absences/{absenceId}", new { MinutesPerDay = 240 }, Ct);
        AssertStatus(HttpStatusCode.OK, partial);
        Assert.Equal(240, (await partial.JsonAsync()).GetProperty("MinutesPerDay").GetInt32());

        using var halfDay = await GetCardAsync(developerBrowser, developer.User.Id, workday, workday);
        AssertStatus(HttpStatusCode.OK, halfDay);
        var halfDayCard = await halfDay.JsonAsync();
        var halfDayRow = halfDayCard.GetProperty("Days")[0];
        Assert.Equal(240, halfDayRow.GetProperty("CapacityMinutes").GetInt32());
        Assert.Equal(120, halfDayRow.GetProperty("ManualMinutes").GetInt32());
        Assert.Equal(120, halfDayRow.GetProperty("BusyMinutes").GetInt32());
        Assert.Equal("50", halfDayRow.GetProperty("LoadPercent").GetString());

        using var overlap = await PostAbsenceAsync(developerBrowser, new
        {
            FromDate = workday.AddDays(1).ToString("yyyy-MM-dd"),
            ToDate = workday.AddDays(2).ToString("yyyy-MM-dd"),
            Type = "SickLeave",
        });
        AssertStatus(HttpStatusCode.Created, overlap);
        using var overlapping = await PostAbsenceAsync(developerBrowser, new
        {
            FromDate = workday.ToString("yyyy-MM-dd"),
            ToDate = workday.ToString("yyyy-MM-dd"),
            Type = "DayOff",
        });
        AssertStatus(HttpStatusCode.Conflict, overlapping);
        var overlapBody = await overlap.JsonAsync();
        using var overlapDelete = await developerBrowser.DeleteAsync(
            $"/api/v1/absences/{overlapBody.GetProperty("Id").GetGuid()}", Ct);
        AssertStatus(HttpStatusCode.NoContent, overlapDelete);

        using var foreignList = await otherBrowser.GetApiAsync(
            $"/api/v1/absences?userId={developer.User.Id}" +
            $"&from={workday:yyyy-MM-dd}&to={workday:yyyy-MM-dd}");
        AssertStatus(HttpStatusCode.Forbidden, foreignList);
        using var foreignPatch = await otherBrowser.PatchAsJsonAsync(
            $"/api/v1/absences/{absenceId}", new { Type = "DayOff" }, Ct);
        AssertStatus(HttpStatusCode.Forbidden, foreignPatch);
        using var foreignDelete = await otherBrowser.DeleteAsync(
            $"/api/v1/absences/{absenceId}", Ct);
        AssertStatus(HttpStatusCode.Forbidden, foreignDelete);

        using var ownList = await developerBrowser.GetApiAsync(
            $"/api/v1/absences?from={workday:yyyy-MM-dd}&to={workday:yyyy-MM-dd}");
        AssertStatus(HttpStatusCode.OK, ownList);
        Assert.Equal(1, (await ownList.JsonAsync()).GetArrayLength());

        using var deleted = await developerBrowser.DeleteAsync(
            $"/api/v1/absences/{absenceId}", Ct);
        AssertStatus(HttpStatusCode.NoContent, deleted);
    }

    [Fact]
    public async Task Team_workload_aggregates_ai_activity_manual_hours_and_presence()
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
        var (projectId, stageId) = await CreateProjectAndStageAsync(admin);
        var today = LocalToday();
        var workday = PreviousWorkday(today);
        var now = Factory.Clock.GetUtcNow();
        var agentId = Guid.CreateVersion7(now);

        await Factory.WithDatabaseAsync(async db =>
        {
            db.Agents.Add(new Agent
            {
                Id = agentId,
                UserId = developer.User.Id,
                MachineId = "machine-1",
                Name = "Тестовая машина",
                Os = "Windows",
                Version = "1.0.0",
                TimeZone = "Europe/Moscow",
                CreatedAt = now.AddDays(-30),
                LastSeenAt = now.AddMinutes(-2),
                LastHeartbeatAt = now.AddMinutes(-2),
                LastStatus = "active",
                Status = AgentStatus.Active,
            });

            var session = new WorkSession
            {
                Id = Guid.CreateVersion7(now),
                AgentId = agentId,
                UserId = developer.User.Id,
                ProjectId = projectId,
                ExternalSessionId = "session-1",
                ProjectKey = "accounting",
                RepositoryUrl = "https://example.test/accounting",
                RepositoryKey = "https://example.test/accounting",
                StartedAt = WorkloadTime.StartOfDayUtc(workday, TimeZoneInfo.Utc).AddHours(9),
                EndedAt = WorkloadTime.StartOfDayUtc(workday, TimeZoneInfo.Utc).AddHours(11),
                TimeZone = "Europe/Moscow",
                AgentVersion = "1.0.0",
                IsFinal = true,
                Revision = 1,
                TurnCount = 2,
                ActiveSeconds = 3600,
                PayloadHash = "hash-1",
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
            };
            db.WorkSessions.Add(session);
            db.WorkTurns.AddRange(
                NewTurn(session.Id, projectId, stageId, workday, 1, 1800, 1500),
                NewTurn(session.Id, projectId, stageId, workday, 2, 1800, 2500));
            db.Commits.Add(new Commit
            {
                Id = Guid.CreateVersion7(now),
                AgentId = agentId,
                UserId = developer.User.Id,
                ProjectId = projectId,
                StageId = stageId,
                ProjectKey = "accounting",
                RepositoryUrl = "https://example.test/accounting",
                RepositoryKey = "https://example.test/accounting",
                Sha = "abc123",
                CommittedAt = WorkloadTime.StartOfDayUtc(workday, TimeZoneInfo.Utc).AddHours(12),
                ReceivedAt = now,
            });
            await db.SaveChangesAsync(Ct);
            return true;
        });

        using var manual = await PostManualAsync(admin, new
        {
            UserId = developer.User.Id,
            WorkDate = workday.ToString("yyyy-MM-dd"),
            ProjectId = projectId,
            StageId = stageId,
            Minutes = 120,
            Category = "Review",
        });
        AssertStatus(HttpStatusCode.Created, manual);

        using var team = await admin.GetApiAsync(
            $"/api/v1/workload?from={workday:yyyy-MM-dd}&to={workday:yyyy-MM-dd}");
        AssertStatus(HttpStatusCode.OK, team);
        var teamBody = await team.JsonAsync();
        var member = teamBody.GetProperty("Members").EnumerateArray()
            .Single(item => item.GetProperty("UserId").GetGuid() == developer.User.Id);
        Assert.Equal("Online", member.GetProperty("Presence").GetString());
        var day = member.GetProperty("Days").EnumerateArray()
            .Single(item => item.GetProperty("Date").GetString() == workday.ToString("yyyy-MM-dd"));
        Assert.Equal(60, day.GetProperty("ActiveMinutes").GetInt32());
        Assert.Equal(120, day.GetProperty("ManualMinutes").GetInt32());
        Assert.Equal(180, day.GetProperty("BusyMinutes").GetInt32());
        Assert.Equal(480, day.GetProperty("CapacityMinutes").GetInt32());
        Assert.Equal("37.5", day.GetProperty("LoadPercent").GetString());
        Assert.Equal("33.33", day.GetProperty("AiSharePercent").GetString());
        Assert.Equal(4000, day.GetProperty("TokensTotal").GetInt64());
        Assert.Equal(1, day.GetProperty("Sessions").GetInt32());
        Assert.Equal(2, day.GetProperty("Turns").GetInt32());
        Assert.Equal(1, day.GetProperty("Commits").GetInt32());
        Assert.Equal(180, member.GetProperty("Totals").GetProperty("BusyMinutes").GetInt32());
        Assert.Equal(4000, member.GetProperty("Totals").GetProperty("TokensTotal").GetInt64());

        using var card = await GetCardAsync(developerBrowser, developer.User.Id, workday, workday);
        AssertStatus(HttpStatusCode.OK, card);
        var cardBody = await card.JsonAsync();
        Assert.Equal(1, cardBody.GetProperty("ManualEntries").GetArrayLength());
        Assert.Equal(1, cardBody.GetProperty("RecentSessions").GetArrayLength());
        Assert.Equal(1, cardBody.GetProperty("Stages").GetArrayLength());
        Assert.True(cardBody.GetProperty("CanEditManualTime").GetBoolean());
        Assert.Equal("Стадия 03", cardBody.GetProperty("Stages")[0].GetProperty("StageTitle").GetString());

        using var forbiddenTeam = await outsiderBrowser.GetApiAsync("/api/v1/workload");
        AssertStatus(HttpStatusCode.Forbidden, forbiddenTeam);
        using var viewerTeam = await viewerBrowser.GetApiAsync("/api/v1/workload");
        AssertStatus(HttpStatusCode.Forbidden, viewerTeam);
        using var foreignCard = await GetCardAsync(outsiderBrowser, developer.User.Id, workday, workday);
        AssertStatus(HttpStatusCode.Forbidden, foreignCard);

        await SetAgentSeenAsync(agentId, now.AddMinutes(-15));
        using var idle = await admin.GetApiAsync("/api/v1/workload");
        AssertStatus(HttpStatusCode.OK, idle);
        Assert.Equal(
            "Idle",
            (await idle.JsonAsync()).GetProperty("Members").EnumerateArray()
                .Single(item => item.GetProperty("UserId").GetGuid() == developer.User.Id)
                .GetProperty("Presence").GetString());

        await SetAgentSeenAsync(agentId, now.AddMinutes(-45));
        using var offline = await admin.GetApiAsync("/api/v1/workload");
        AssertStatus(HttpStatusCode.OK, offline);
        Assert.Equal(
            "Offline",
            (await offline.JsonAsync()).GetProperty("Members").EnumerateArray()
                .Single(item => item.GetProperty("UserId").GetGuid() == developer.User.Id)
                .GetProperty("Presence").GetString());

        using var badRange = await admin.GetApiAsync(
            $"/api/v1/workload?from={today:yyyy-MM-dd}&to={today.AddDays(-1):yyyy-MM-dd}");
        AssertStatus(HttpStatusCode.BadRequest, badRange);
        using var longRange = await admin.GetApiAsync(
            $"/api/v1/workload?from={today.AddDays(-90):yyyy-MM-dd}&to={today:yyyy-MM-dd}");
        AssertStatus(HttpStatusCode.BadRequest, longRange);
    }

    private async Task<HttpClient> AdminBrowserAsync()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        return admin;
    }

    private async Task<(Guid ProjectId, Guid StageId)> CreateProjectAndStageAsync(HttpClient admin)
    {
        using var project = await admin.PostApiAsync("/api/v1/projects", new
        {
            Key = "accounting",
            Name = "Бухгалтерия",
        });
        AssertStatus(HttpStatusCode.Created, project);
        var projectId = (await project.JsonAsync()).GetProperty("Id").GetGuid();
        using var stage = await admin.PostApiAsync($"/api/v1/projects/{projectId}/stages", new
        {
            Key = "03",
            Title = "Стадия 03",
        });
        AssertStatus(HttpStatusCode.Created, stage);
        return (projectId, (await stage.JsonAsync()).GetProperty("Id").GetGuid());
    }

    private async Task SetAgentSeenAsync(Guid agentId, DateTimeOffset lastSeenAt) =>
        await Factory.WithDatabaseAsync(async db =>
        {
            var agent = await db.Agents.SingleAsync(item => item.Id == agentId);
            agent.LastSeenAt = lastSeenAt;
            agent.LastHeartbeatAt = lastSeenAt;
            await db.SaveChangesAsync(Ct);
            return true;
        });

    private static WorkTurn NewTurn(
        Guid sessionId,
        Guid projectId,
        Guid stageId,
        DateOnly date,
        int seq,
        double activeSeconds,
        long tokens)
    {
        var start = WorkloadTime.StartOfDayUtc(date, TimeZoneInfo.Utc).AddHours(9 + seq);
        return new WorkTurn
        {
            Id = Guid.CreateVersion7(start),
            SessionId = sessionId,
            ProjectId = projectId,
            StageId = stageId,
            TurnId = $"turn-{seq}",
            Seq = seq,
            StartedAt = start,
            EndedAt = start.AddMinutes(30),
            Model = "claude",
            ActiveSeconds = activeSeconds,
            TokensInput = tokens,
        };
    }

    private DateOnly LocalToday() =>
        WorkloadTime.Today(
            Factory.Clock.GetUtcNow(), WorkloadTime.Resolve("Europe/Moscow"));

    private static DateOnly PreviousWorkday(DateOnly date)
    {
        var candidate = date.AddDays(-1);
        while (candidate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            candidate = candidate.AddDays(-1);
        }

        return candidate;
    }

    private static Task<HttpResponseMessage> PostManualAsync(
        HttpClient client, object body, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/manual-time")
        {
            Content = JsonContent.Create(body),
        };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(request, Ct);
    }

    private static Task<HttpResponseMessage> PatchManualAsync(
        HttpClient client, Guid id, object body) =>
        client.PatchAsJsonAsync($"/api/v1/manual-time/{id}", body, Ct);

    private static Task<HttpResponseMessage> PostAbsenceAsync(HttpClient client, object body) =>
        client.PostAsJsonAsync("/api/v1/absences", body, Ct);

    private static Task<HttpResponseMessage> GetCardAsync(
        HttpClient client, Guid userId, DateOnly from, DateOnly to) =>
        client.GetApiAsync(
            $"/api/v1/developers/{userId}/workload?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
}
