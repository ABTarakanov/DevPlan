using System.Net;
using System.Net.Http.Json;
using DevPlan.Domain.Audit;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Retention;

/// <summary>Сроки хранения и очистка: настройки только администратору, агрегация и удаление старых ходов.</summary>
public sealed class RetentionTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Admin_can_read_and_update_settings_and_developer_is_forbidden()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin", AccessRoles.Admin);
        await Factory.CreateUserWithTwoFactorAsync("dev", AccessRoles.Developer);

        using var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");

        using var current = await admin.GetApiAsync("/api/v1/settings/retention");
        AssertStatus(HttpStatusCode.OK, current);
        Assert.Equal(90, (await current.JsonAsync()).GetProperty("TurnsDays").GetInt32());

        using var updated = await admin.PutAsJsonAsync(
            new Uri("/api/v1/settings/retention", UriKind.Relative),
            new
            {
                TurnsDays = 30,
                SessionsMonths = 12,
                CommitsMonths = 12,
                DailyMetricsMonths = 36,
                ForecastMonths = 12,
                AuditMonths = 12,
                IngestDays = 14,
                AlertsMonths = 6,
            },
            Ct);
        AssertStatus(HttpStatusCode.OK, updated);
        var body = await updated.JsonAsync();
        Assert.Equal(30, body.GetProperty("TurnsDays").GetInt32());
        Assert.Equal(14, body.GetProperty("IngestDays").GetInt32());

        using var dev = Factory.CreateBrowser();
        await dev.SignInWithTwoFactorAsync(Factory, "dev");
        using var forbidden = await dev.GetApiAsync("/api/v1/settings/retention");
        AssertStatus(HttpStatusCode.Forbidden, forbidden);
    }

    [Fact]
    public async Task Cleanup_aggregates_old_turns_then_deletes_raw_data()
    {
        var user = await Factory.CreateUserAsync("retention-dev", AccessRoles.Developer);
        var now = Factory.Clock.GetUtcNow();
        var agentId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        await Factory.WithDatabaseAsync(async db =>
        {
            db.Agents.Add(new Agent
            {
                Id = agentId,
                UserId = user.Id,
                MachineId = "retention-machine",
                Name = "Retention",
                Os = "Windows",
                Version = "1.0.0",
                TimeZone = "Europe/Moscow",
                CreatedAt = now.AddDays(-120),
                LastSeenAt = now.AddDays(-100),
                Status = AgentStatus.Active,
            });
            db.WorkSessions.Add(new WorkSession
            {
                Id = sessionId,
                AgentId = agentId,
                UserId = user.Id,
                ExternalSessionId = "retention-session",
                ProjectKey = "retention",
                RepositoryUrl = "https://git.example.test/retention.git",
                RepositoryKey = "https://git.example.test/retention",
                StartedAt = now.AddDays(-100),
                EndedAt = now.AddDays(-100).AddHours(1),
                TimeZone = "Europe/Moscow",
                AgentVersion = "1.0.0",
                IsFinal = true,
                Revision = 1,
                PayloadHash = "hash",
                CreatedAt = now.AddDays(-100),
                UpdatedAt = now.AddDays(-100),
            });
            db.WorkTurns.Add(new WorkTurn
            {
                Id = Guid.NewGuid(),
                SessionId = sessionId,
                TurnId = "retention-turn",
                Seq = 1,
                StartedAt = now.AddDays(-100),
                EndedAt = now.AddDays(-100).AddMinutes(10),
                Model = "test-model",
                ActiveSeconds = 600,
                TokensInput = 100,
                TokensOutput = 50,
            });
            await db.SaveChangesAsync(Ct);
            return true;
        });

        await Factory.CreateUserWithTwoFactorAsync("admin", AccessRoles.Admin);
        using var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        using var updated = await admin.PutAsJsonAsync(
            new Uri("/api/v1/settings/retention", UriKind.Relative),
            new
            {
                TurnsDays = 7,
                SessionsMonths = 1,
                CommitsMonths = 24,
                DailyMetricsMonths = 36,
                ForecastMonths = 24,
                AuditMonths = 24,
                IngestDays = 30,
                AlertsMonths = 12,
            },
            Ct);
        AssertStatus(HttpStatusCode.OK, updated);

        using var run = await admin.PostApiAsync("/api/v1/settings/retention/run");
        AssertStatus(HttpStatusCode.OK, run);
        var result = (await run.JsonAsync()).GetProperty("Result");
        Assert.Equal(1, result.GetProperty("AggregatedDailyMetrics").GetInt32());
        Assert.Equal(1, result.GetProperty("DeletedTurns").GetInt32());
        Assert.Equal(1, result.GetProperty("DeletedSessions").GetInt32());

        var state = await Factory.WithDatabaseAsync(async db => new
        {
            Turns = await db.WorkTurns.CountAsync(Ct),
            Sessions = await db.WorkSessions.CountAsync(Ct),
            Metrics = await db.DailyMetrics.SingleAsync(Ct),
            Audit = await db.AuditEntries.CountAsync(
                entry => entry.Action == AuditActions.RetentionCleanup, Ct),
        });
        Assert.Equal(0, state.Turns);
        Assert.Equal(0, state.Sessions);
        Assert.Equal(150, state.Metrics.TokensTotal);
        Assert.Equal(1, state.Metrics.Turns);
        Assert.Equal(1, state.Audit);
    }
}
